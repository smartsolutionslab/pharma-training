using SmartSolutionsLab.PharmaTraining.Integration.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// #677: Editorial's index of published course content, in the editorial service's own database, serves a text
/// chapter's passage and never one of a chapter of any other kind, not even a passage stored before the change: a PDF
/// chapter's extracted text indexed beside the text chapter's, or a video chapter's passage, standing in for a kind
/// added later. Each test first finds the stored passage through the raw index, so it cannot pass for want of one, among
/// the nearest rather than at the top: another course's passage that holds a twin of the word lies nearer (#789), and
/// each test indexes such a rival on purpose. The version is saved through the module's DbContext, built through the
/// Domain as the host builds it; no test calls a real model.
/// </summary>
public sealed class EditorialCourseContentIndexTests : IAsyncDisposable
{
    /// <summary>How many passages every search here asks for: the most Editorial's search answers.</summary>
    private const int Breadth = SearchCourseContent.MaximumCount;

    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly PersonIdentifier Author = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Reviewer = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly ReviewerName AuthorsName = ReviewerName.From("Erika Editor");
    private static readonly CourseDescription Description = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    private readonly FakeEmbeddingGenerator generator = new(VectorTables.Dimensions);
    private readonly NpgsqlDataSource dataSource;
    private readonly EditorialDbContext context;
    private readonly ModuleVectorIndex<EditorialDbContext> raw;
    private readonly CourseContentIndex index;
    private readonly List<string> rivals = [];

    public EditorialCourseContentIndexTests(ApplicationDatabase database)
    {
        var connectionString = database.ServiceDatabases["editorial"];
        dataSource = VectorTables.DataSource(connectionString);
        context = new EditorialDbContext(
            new DbContextOptionsBuilder<EditorialDbContext>().UseNpgsql(connectionString).Options,
            NoReactions.Dependencies());
        raw = new ModuleVectorIndex<EditorialDbContext>(() => dataSource, generator);
        index = new CourseContentIndex(context, raw, NullLogger<CourseContentIndex>.Instance);
    }

    [Fact]
    public async Task A_search_drops_a_stored_passage_of_a_pdf_chapter_and_keeps_the_text_chapters_passage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var textWord = $"Handregel{Guid.CreateVersion7():N}";
        var pdfWord = $"Lagerregel{Guid.CreateVersion7():N}";
        var textBody = $"Er heißt {textWord} und gilt täglich.";
        var pdfBody = $"Lagerung nach {pdfWord} getrennt.";
        var text = Chapter.OfText(
            ChapterIdentifier.New(),
            ChapterTitle.From("Flächendesinfektion"),
            MarkdownText.From(textBody));
        var pdf = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Complete,
            PdfText.From(pdfBody));
        var version = PublishedWith($"Hygiene {Guid.CreateVersion7()}", text, pdf);
        await SaveAsync(version, cancellationToken);
        // The index as the publish left it before #677: the PDF chapter's extracted text beside the text chapter's.
        await IndexRivalAsync(pdfWord, cancellationToken);
        await index.ReplaceCourseAsync(
            version.Course,
            [Passage(version, text, textBody), Passage(version, pdf, pdfBody)],
            cancellationToken);
        await ShouldHoldAmongTheNearestAsync(pdfWord, KeyOf(version, pdf), cancellationToken);

        var pdfHits = await index.SearchPublishedAsync(
            SearchQuestion.From(pdfWord),
            SearchCount.From(Breadth),
            cancellationToken);
        var textHits = await index.SearchPublishedAsync(
            SearchQuestion.From(textWord),
            SearchCount.From(Breadth),
            cancellationToken);

        pdfHits.ShouldNotContain(
            hit => hit.Chapter == pdf.Id,
            "a PDF chapter's extracted text is never served, not even from a passage stored before");
        textHits.ShouldContain(
            hit => hit.Chapter == text.Id,
            "the text chapter's passage is still served");
    }

    /// <summary>
    /// The search serves the one kind it indexes, not every kind but PDF: a video chapter's passage under its key, which
    /// no publish stores, stands in for a chapter of a kind added later, whose passage is never served either.
    /// </summary>
    [Fact]
    public async Task A_search_never_serves_a_stored_passage_of_a_chapter_of_a_kind_it_does_not_index()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var textWord = $"Handregel{Guid.CreateVersion7():N}";
        var videoWord = $"Filmregel{Guid.CreateVersion7():N}";
        var textBody = $"Er heißt {textWord} und gilt täglich.";
        var videoBody = $"Der Film zeigt {videoWord} Schritt für Schritt.";
        var text = Chapter.OfText(
            ChapterIdentifier.New(),
            ChapterTitle.From("Flächendesinfektion"),
            MarkdownText.From(textBody));
        var video = Chapter.OfVideo(
            ChapterIdentifier.New(),
            ChapterTitle.From("Einweisung"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.mp4"),
            VideoDuration.From(90));
        var version = PublishedWith($"Hygiene {Guid.CreateVersion7()}", text, video);
        await SaveAsync(version, cancellationToken);
        await IndexRivalAsync(videoWord, cancellationToken);
        await index.ReplaceCourseAsync(
            version.Course,
            [Passage(version, text, textBody), Passage(version, video, videoBody)],
            cancellationToken);
        await ShouldHoldAmongTheNearestAsync(videoWord, KeyOf(version, video), cancellationToken);

        var videoHits = await index.SearchPublishedAsync(
            SearchQuestion.From(videoWord),
            SearchCount.From(Breadth),
            cancellationToken);
        var textHits = await index.SearchPublishedAsync(
            SearchQuestion.From(textWord),
            SearchCount.From(Breadth),
            cancellationToken);

        videoHits.ShouldNotContain(
            hit => hit.Chapter == video.Id,
            "a passage of a chapter that is not a text chapter is never served, whatever its kind");
        textHits.ShouldContain(
            hit => hit.Chapter == text.Id,
            "the text chapter's passage is still served");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var rival in rivals)
        {
            await raw.RemoveAsync(rival, CancellationToken.None);
        }

        await context.DisposeAsync();
        await dataSource.DisposeAsync();
        generator.Dispose();
    }

    /// <summary>The key of a chapter's first passage, as the index keys it (#616 D3).</summary>
    private static string KeyOf(
        CourseVersion version,
        Chapter chapter) =>
        $"course/{version.Course.Value:N}/version/{version.Id.Value:N}/chapter/{chapter.Id.Value:N}/1";

    /// <summary>A chapter's first passage, keyed and headed as the index keys and heads it (#616 D3).</summary>
    private static CourseContentPassage Passage(
        CourseVersion version,
        Chapter chapter,
        string body) =>
        new(
            PassageKey.From(KeyOf(version, chapter)),
            PassageText.From($"{version.Title.Value} — {chapter.Title.Value}\n\n{body}"));

    /// <summary>A version published with exactly the given chapters, its one approved question on the first.</summary>
    private static CourseVersion PublishedWith(
        string title,
        params Chapter[] chapters)
    {
        var version = CourseVersion.DraftFirst(
            CourseVersionIdentifier.New(),
            CourseIdentifier.New(),
            CourseTitle.From(title),
            Author);
        foreach (var chapter in chapters)
        {
            (version.AddChapter(chapter) is ChapterIdentifier).ShouldBeTrue();
        }

        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author) is Unit).ShouldBeTrue();
        var question = QuestionIdentifier.New();
        (version.AddQuestion(
            question,
            SingleChoice(chapters[0].Id),
            AnswerOptionIdentifier.New) is QuestionIdentifier).ShouldBeTrue();
        (version.ApproveQuestion(question, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(Description) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    private static DraftedQuestion SingleChoice(ChapterIdentifier chapter) =>
        new(
            QuestionText.From("Wann desinfizieren Sie die Hände?"),
            QuestionType.SingleChoice,
            chapter,
            [
                (AnswerText.From("Vor jedem Kundenkontakt mit Rezeptur"), Correctness.Correct),
                (AnswerText.From("Einmal am Tag"), Correctness.Incorrect),
            ]);

    /// <summary>
    /// #789: another course's passage in the raw index, nearer to <paramref name="word"/> than a passage that merely
    /// holds the word: a twin of the word, three times, under a key of a course nobody published. Disposing removes it.
    /// </summary>
    private async Task IndexRivalAsync(
        string word,
        CancellationToken cancellationToken)
    {
        var twin = generator.TwinOf(word);
        var (course, version, chapter) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var key = $"course/{course:N}/version/{version:N}/chapter/{chapter:N}/1";
        rivals.Add(key);
        var text = $"Hygiene {Guid.CreateVersion7()} — Aushang\n\n{twin} {twin} {twin}";
        await raw.IndexAsync(key, text, cancellationToken);
    }

    private async Task SaveAsync(
        CourseVersion version,
        CancellationToken cancellationToken)
    {
        context.Add(version);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The raw index, beneath the module's, finds the passage stored under <paramref name="key"/>, which alone of the
    /// course's holds <paramref name="word"/>, among the <see cref="Breadth"/> nearest to it: the search the test asks
    /// has that passage to drop. It looks among them, not at the top, since another course's passage may lie nearer
    /// (#789), as each test's rival does.
    /// </summary>
    private async Task ShouldHoldAmongTheNearestAsync(
        string word,
        string key,
        CancellationToken cancellationToken)
    {
        var nearest = await raw.SearchAsync(word, Breadth, cancellationToken);

        nearest.Select(passage => passage.Key).ShouldContain(
            key,
            "the index holds the passage the search is asked to drop");
    }
}
