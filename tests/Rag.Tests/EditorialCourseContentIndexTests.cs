using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// #677: Editorial's index of published course content, in the editorial service's own database, serves a text
/// chapter's passage and never a PDF chapter's, not even a passage stored before the change, when the PDF's extracted
/// text was indexed beside the text chapter's. The version is saved through the module's DbContext, built through the
/// Domain as the host builds it; no test calls a real model.
/// </summary>
public sealed class EditorialCourseContentIndexTests(ApplicationDatabase database)
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly PersonId Author = PersonId.From(Guid.CreateVersion7());
    private static readonly PersonId Reviewer = PersonId.From(Guid.CreateVersion7());
    private static readonly ReviewerName AuthorsName = ReviewerName.From("Erika Editor");
    private static readonly CourseDescription Description = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    [Fact]
    public async Task A_search_drops_a_stored_passage_of_a_pdf_chapter_and_keeps_the_text_chapters_passage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var textWord = $"Handregel{Guid.CreateVersion7():N}";
        var pdfWord = $"Lagerregel{Guid.CreateVersion7():N}";
        var textBody = $"Er heißt {textWord} und gilt täglich.";
        var pdfBody = $"Lagerung nach {pdfWord} getrennt.";
        var text = Chapter.OfText(
            ChapterId.New(),
            ChapterTitle.From("Flächendesinfektion"),
            MarkdownText.From(textBody));
        var pdf = Chapter.OfPdf(
            ChapterId.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Complete,
            PdfText.From(pdfBody));
        var version = PublishedWith($"Hygiene {Guid.CreateVersion7()}", text, pdf);
        var connectionString = database.ServiceDatabases["editorial"];
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var context = new EditorialDbContext(
            new DbContextOptionsBuilder<EditorialDbContext>().UseNpgsql(connectionString).Options,
            services);
        context.Add(version);
        await context.SaveChangesAsync(cancellationToken);
        await using var dataSource = VectorTables.DataSource(connectionString);
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var index = new CourseContentIndex(
            context,
            new ModuleVectorIndex<EditorialDbContext>(dataSource, generator),
            NullLogger<CourseContentIndex>.Instance);
        // The index as the publish left it before #677: the PDF chapter's extracted text beside the text chapter's.
        await index.ReplaceCourseAsync(
            version.Course,
            [Passage(version, text, textBody), Passage(version, pdf, pdfBody)],
            cancellationToken);

        var pdfHits = await index.SearchPublishedAsync(pdfWord, 8, cancellationToken);
        var textHits = await index.SearchPublishedAsync(textWord, 8, cancellationToken);

        pdfHits.ShouldNotContain(
            hit => hit.Chapter == pdf.Id,
            "a PDF chapter's extracted text is never served, not even from a passage stored before");
        textHits.ShouldContain(
            hit => hit.Chapter == text.Id,
            "the text chapter's passage is still served");
    }

    /// <summary>A chapter's first passage, keyed and headed as the index keys and heads it (#616 D3).</summary>
    private static CourseContentPassage Passage(
        CourseVersion version,
        Chapter chapter,
        string body) =>
        new(
            $"course/{version.Course.Value:N}/version/{version.Id.Value:N}/chapter/{chapter.Id.Value:N}/1",
            $"{version.Title.Value} — {chapter.Title.Value}\n\n{body}");

    /// <summary>A version published with exactly the given chapters, its one approved question on the first.</summary>
    private static CourseVersion PublishedWith(
        string title,
        params Chapter[] chapters)
    {
        var version = CourseVersion.DraftFirst(CourseVersionId.New(), CourseId.New(), CourseTitle.From(title), Author);
        foreach (var chapter in chapters)
        {
            version.AddChapter(chapter).IsSuccess.ShouldBeTrue();
        }

        version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(1), ScorePercent.From(80), RecurrenceInterval.Yearly),
            Author).IsSuccess.ShouldBeTrue();
        var question = version.AddQuestion(QuestionId.New(), SingleChoice(chapters[0].Id), AnswerOptionId.New).Value;
        version.ApproveQuestion(question, Author, AuthorsName, Now).IsSuccess.ShouldBeTrue();
        version.Describe(Description).IsSuccess.ShouldBeTrue();
        version.SubmitForReview(Author).IsSuccess.ShouldBeTrue();
        version.Publish(Reviewer, ReviewPolicy.FourEyes, Now).IsSuccess.ShouldBeTrue();
        return version;
    }

    private static DraftedQuestion SingleChoice(ChapterId chapter) =>
        new(
            QuestionText.From("Wann desinfizieren Sie die Hände?"),
            QuestionType.SingleChoice,
            chapter,
            [
                (AnswerText.From("Vor jedem Kundenkontakt mit Rezeptur"), Correctness.Correct),
                (AnswerText.From("Einmal am Tag"), Correctness.Incorrect),
            ]);
}
