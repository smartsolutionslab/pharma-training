using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Llm;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #616 (D5, D6): Editorial's own request to index a course makes the index match what is published: the published
/// version's passages under the course, or none; it reads again after the write and throws when the published version
/// changed meanwhile, so the retry indexes what is published then; without an embeddings model it logs a warning naming
/// the course and returns, and any other failure propagates to be retried and dead-lettered.
/// </summary>
public class CourseContentIndexRequestedV1ConsumerTests
{
    private readonly InMemoryCourseVersionStore store = new();
    private readonly RecordingCourseContentIndex index = new();
    private readonly FakeLogger<CourseContentIndexRequestedV1Consumer> logger = new();

    [Fact]
    public async Task A_request_indexes_the_published_versions_passages_under_its_course()
    {
        var published = Published("Hygiene 2027");
        store.Stored.Add(published);
        store.Stored.Add(NextInReview(published));

        await HandleAsync(published.Course);

        var replaced = index.Replacements.ShouldHaveSingleItem();
        replaced.Course.ShouldBe(published.Course);
        replaced.Passages.ShouldNotBeEmpty();
        replaced.Passages.ShouldBe(CourseContentPassages.Of(published));
    }

    /// <summary>
    /// #677: the request is how a republish removes a PDF passage indexed before the change, so the replacement
    /// holds the text chapter's passages alone, never the PDF chapter's extracted text.
    /// </summary>
    [Fact]
    public async Task A_request_for_a_course_whose_published_version_has_a_pdf_chapter_replaces_its_passages_with_the_text_chapters_alone()
    {
        const string extracted = "Zytostatika werden getrennt von anderen Arzneimitteln gelagert.";
        var text = TextChapter(
            ChapterId.New(),
            "Händehygiene",
            "Hände vor und nach jedem Kundenkontakt desinfizieren.");
        var pdf = Chapter.OfPdf(
            ChapterId.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Complete,
            PdfText.From(extracted));
        var published = PublishedWith("Lagerung 2027", text, pdf);
        store.Stored.Add(published);
        var textChapter = $"course/{published.Course.Value:N}/version/{published.Id.Value:N}/chapter/{text.Id.Value:N}/";

        await HandleAsync(published.Course);

        var replaced = index.Replacements.ShouldHaveSingleItem();
        replaced.Course.ShouldBe(published.Course);
        replaced.Passages.ShouldNotBeEmpty();
        replaced.Passages.ShouldAllBe(
            passage => passage.Key.StartsWith(textChapter, StringComparison.Ordinal),
            "only the text chapter gives passages");
        replaced.Passages.ShouldAllBe(
            passage => !passage.Text.Contains(extracted, StringComparison.Ordinal),
            "a PDF's extracted text is never indexed");
    }

    [Fact]
    public async Task A_request_for_a_course_with_no_published_version_replaces_its_passages_with_none()
    {
        var retired = Published("Hygiene 2027");
        retired.Retire(Author, Now).IsSuccess.ShouldBeTrue();
        store.Stored.Add(retired);
        store.Stored.Add(InReview("Lagerung 2027"));

        await HandleAsync(retired.Course);

        var replaced = index.Replacements.ShouldHaveSingleItem();
        replaced.Course.ShouldBe(retired.Course);
        replaced.Passages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_request_whose_published_version_changed_after_the_write_throws_naming_the_course()
    {
        var published = Published("Hygiene 2027");
        var successor = NextInReview(published);
        store.Stored.Add(published);
        store.Stored.Add(successor);
        index.WhileReplacing = () =>
        {
            published.Retire(Author, Now).IsSuccess.ShouldBeTrue();
            successor.Publish(Reviewer, ReviewPolicy.FourEyes, Now).IsSuccess.ShouldBeTrue();
        };

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => HandleAsync(published.Course));

        thrown.ShouldNotBeOfType<ModelNotConfiguredException>();
        thrown.Message.ShouldContain(published.Course.Value.ToString());
        index.Replacements.ShouldHaveSingleItem().Passages.ShouldBe(CourseContentPassages.Of(published));
    }

    [Fact]
    public async Task A_request_without_an_embeddings_model_logs_a_warning_naming_the_course_and_returns()
    {
        var published = Published("Hygiene 2027");
        store.Stored.Add(published);
        index.Failure = new ModelNotConfiguredException(
            "AzureOpenAI:EmbeddingDeployment",
            "azure-openai-embedding-deployment");

        await HandleAsync(published.Course);

        index.Replacements.ShouldHaveSingleItem();
        var line = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Warning);
        line.Message.ShouldContain(published.Course.Value.ToString());
    }

    [Fact]
    public async Task A_request_whose_index_fails_otherwise_rethrows_the_failure()
    {
        var published = Published("Hygiene 2027");
        store.Stored.Add(published);
        var failure = new HttpRequestException("The embeddings provider answered 429.");
        index.Failure = failure;

        var thrown = await Should.ThrowAsync<HttpRequestException>(() => HandleAsync(published.Course));

        thrown.ShouldBeSameAs(failure);
        logger.Collector.GetSnapshot().ShouldNotContain(line => line.Level == LogLevel.Warning);
    }

    private Task HandleAsync(CourseId course) =>
        new CourseContentIndexRequestedV1Consumer(store, index, logger).HandleAsync(
            Requested(course),
            TestContext.Current.CancellationToken);

    private static CourseContentIndexRequestedV1 Requested(CourseId course) =>
        new(course.Value)
        {
            Metadata = new EventMetadata(
                Guid.CreateVersion7(),
                new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero))
        };
}
