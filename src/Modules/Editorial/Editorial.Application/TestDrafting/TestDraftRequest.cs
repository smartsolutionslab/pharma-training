using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.TestDrafting;

/// <summary>
/// What the AI test draft asks the model for, worked out from the version before the model is called (ADR 0008): its
/// chapters with text (a text chapter's Markdown, a PDF's extracted text), numbered together from one in the version's
/// order, and the blueprint's count less the questions the draft keeps (every one but the AI-drafted ones that are
/// untouched, never approved and unreviewed, #245), split evenly over them with the remainder on the first ones. Video
/// chapters and PDF chapters without text are left out, and the PDF chapters drafted from text cut at a limit are named,
/// each in the version's order, so the editor knows. Text chapters are sent whole; too many of them are refused. The PDFs
/// share what the titles and text chapters leave of <see cref="MaxCharacters"/>: a PDF shorter than its even share is
/// sent whole, the longer ones are cut to an even share of the rest and named as cut, and a PDF nothing is left for is
/// left out, as is one whose cut would be blank, costing the PDFs after it nothing, so long PDFs never cost the version its
/// draft (#157, #680).
/// </summary>
public sealed record TestDraftRequest(
    IReadOnlyList<TestDraftChapter> Chapters,
    QuestionCount Questions,
    IReadOnlyList<ChapterId> LeftOutChapters,
    IReadOnlyList<ChapterId> TruncatedChapters)
{
    /// <summary>
    /// The most characters of chapter titles and texts one request sends, about 100k tokens, counted before JSON escaping,
    /// which can lengthen them, so the message itself can be longer.
    /// </summary>
    public const int MaxCharacters = 400_000;

    public static Result<TestDraftRequest, ApiError> For(CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        if (version.Status != CourseVersionStatus.Draft)
        {
            return Failure(CourseVersionFailures.From(CourseVersionErrors.NotADraft(version.Id, version.Status)));
        }

        var selection = ChapterTexts.Select(version);
        if (selection.Texts.Count == 0) return Failure(CourseVersionFailures.NoTextChapters());

        // Every question the draft keeps counts: approved ones, copied or hand-written ones even while unreviewed, and AI-drafted
        // ones an editor edited or approved once (#245).
        var kept = version.Questions.Count(question => !question.IsReplacedByAiDraft());
        var requested = version.Blueprint.Questions.Value - kept;
        if (requested <= 0) return Failure(CourseVersionFailures.NothingToDraft());

        // Every title is fixed, with the text chapters (ADR 0008 D6); a PDF's share pays for its text alone.
        var fixedCharacters = ChapterTexts.FixedCharacters(selection, PdfTitles.CountedWithTheTextChapters);
        if (fixedCharacters > MaxCharacters) return Failure(CourseVersionFailures.TooMuchContentToDraft());

        var sent = ChapterTexts.Excerpt(
            version,
            selection,
            MaxCharacters - fixedCharacters,
            PdfTitles.CountedWithTheTextChapters);
        if (sent.Texts.Count == 0) return Failure(CourseVersionFailures.NoTextChapters());

        var share = requested / sent.Texts.Count;
        var remainder = requested % sent.Texts.Count;
        List<TestDraftChapter> chapters = [];
        for (var index = 0; index < sent.Texts.Count; index++)
        {
            var (id, title, kind, text) = sent.Texts[index];
            var source = kind == ChapterKind.Pdf ? TestDraftSource.Pdf : TestDraftSource.Text;
            var quota = QuestionCount.From(share + (index < remainder ? 1 : 0));
            chapters.Add(new TestDraftChapter(index + 1, id, title, source, text, quota));
        }

        var testDraftRequest = new TestDraftRequest(
            chapters,
            QuestionCount.From(requested),
            sent.LeftOutChapters,
            sent.TruncatedChapters);
        return Success(testDraftRequest);
    }
}
