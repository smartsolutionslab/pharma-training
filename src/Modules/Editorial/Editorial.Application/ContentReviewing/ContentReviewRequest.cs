using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;

/// <summary>
/// What the AI content review sends, worked out from the version before the model is called (ADR 0009), whatever state
/// the version is in: its chapters with text (a text chapter's Markdown, a PDF's extracted text), numbered together from
/// one in the version's order. Video chapters and PDF chapters without text are left out, and the PDF chapters reviewed
/// from text cut at a limit are named, each in the version's order, so the editor knows (#302). Text chapters are sent
/// whole, title and Markdown; too many of them are refused. The PDFs share what they leave of
/// <see cref="MaxCharacters"/>, each its title and text: a PDF shorter than its even share is sent whole, the longer ones
/// are cut to an even share of the rest and named as cut, and a PDF whose share does not hold its title and some text
/// that is not blank is left out and named, costing the PDFs after it nothing, so PDFs never cost the version its review.
/// </summary>
public sealed record ContentReviewRequest(
    IReadOnlyList<ContentReviewChapter> Chapters,
    IReadOnlyList<ChapterId> LeftOutChapters,
    IReadOnlyList<ChapterId> TruncatedChapters)
{
    /// <summary>
    /// The most characters of chapter titles and texts one request sends, about 100k tokens, counted before JSON escaping,
    /// which can lengthen them, so the message itself can be longer.
    /// </summary>
    public const int MaxCharacters = 400_000;

    public static Result<ContentReviewRequest, ApiError> For(CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        var selection = ChapterTexts.Select(version);
        if (selection.Texts.Count == 0) return Failure(ContentReviewFailures.NoTextChapters());

        // Only the text chapters' titles are fixed; a PDF's share pays for its own title (ADR 0009 D4, unlike 0008 D6).
        var fixedCharacters = ChapterTexts.FixedCharacters(selection, PdfTitles.PaidFromTheirPdfsShare);
        if (fixedCharacters > MaxCharacters) return Failure(ContentReviewFailures.TooMuchContent());

        var sent = ChapterTexts.Excerpt(
            version,
            selection,
            MaxCharacters - fixedCharacters,
            PdfTitles.PaidFromTheirPdfsShare);
        if (sent.Texts.Count == 0) return Failure(ContentReviewFailures.NoTextChapters());

        List<ContentReviewChapter> chapters = [];
        foreach (var (id, title, kind, text) in sent.Texts)
        {
            var source = kind == ChapterKind.Pdf ? ContentReviewSource.Pdf : ContentReviewSource.Text;
            chapters.Add(new ContentReviewChapter(chapters.Count + 1, id, title, source, text));
        }

        return Success(new ContentReviewRequest(chapters, sent.LeftOutChapters, sent.TruncatedChapters));
    }
}
