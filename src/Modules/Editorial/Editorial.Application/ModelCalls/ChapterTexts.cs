using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// The chapters with text the AI test draft (ADR 0008) and the AI content review (ADR 0009) send, chosen and cut the same
/// way: a text chapter's Markdown and a PDF's extracted text, video chapters and PDF chapters without text left out, text
/// chapters sent whole, and the PDFs sharing what the fixed part leaves of the budget, the shortest first, a PDF within an
/// even share of what is left sent whole and the longer ones cut to an even share of the rest. A PDF nothing is left for,
/// or whose cut would be blank, is left out and costs the PDFs after it nothing (#157, #680). Who pays for a PDF's title
/// is each pipeline's own decision (<see cref="PdfTitles"/>).
/// </summary>
public static class ChapterTexts
{
    /// <summary>
    /// The version's chapters with text, in its order: a text chapter's Markdown, a PDF's text when its extraction is
    /// complete or truncated (a truncated one named as cut); every other chapter is left out.
    /// </summary>
    public static ChapterTextSelection Select(CourseVersion version)
    {
        Ensure.That(version).IsNotNull();

        List<ChapterText> texts = [];
        List<ChapterIdentifier> leftOut = [];
        List<ChapterIdentifier> truncated = [];
        foreach (var chapter in version.Chapters)
        {
            if (chapter is { Kind: ChapterKind.Text, Text: { } markdown })
            {
                var text = new ChapterText(
                    chapter.Id,
                    chapter.Title,
                    ChapterKind.Text,
                    ChapterBody.From(markdown.Value));
                texts.Add(text);
            }
            else if (chapter is { Kind: ChapterKind.Pdf, Extraction: PdfTextExtraction.Complete or PdfTextExtraction.Truncated, ExtractedText: { } extracted })
            {
                var text = new ChapterText(
                    chapter.Id,
                    chapter.Title,
                    ChapterKind.Pdf,
                    ChapterBody.From(extracted.Value));
                texts.Add(text);
                if (chapter.Extraction == PdfTextExtraction.Truncated)
                {
                    truncated.Add(chapter.Id);
                }
            }
            else
            {
                leftOut.Add(chapter.Id);
            }
        }

        return new ChapterTextSelection(texts, leftOut, truncated);
    }

    /// <summary>
    /// The characters every request sends whatever the PDFs get: the text chapters' titles and Markdown, and the PDFs'
    /// titles when <paramref name="titles"/> counts them with the text chapters.
    /// </summary>
    internal static long FixedCharacters(
        ChapterTextSelection selection,
        PdfTitles titles)
    {
        Ensure.That(selection).IsNotNull();

        return selection.Texts.Sum(chapter => chapter.Kind == ChapterKind.Text
            ? (long)chapter.Title.Value.Length + chapter.Text.Value.Length
            : FixedTitleOf(chapter, titles));
    }

    /// <summary>
    /// The selection as it is sent within <paramref name="budget"/>, what the fixed part leaves: text chapters whole, each
    /// PDF cut to its allowance, a PDF whose cut is blank left out (and no longer named as cut), a PDF cut shorter named as
    /// cut; the chapters left out and cut in the version's order.
    /// </summary>
    internal static ChapterTextSelection Excerpt(
        CourseVersion version,
        ChapterTextSelection selection,
        long budget,
        PdfTitles titles)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(selection).IsNotNull();

        var allowances = PdfAllowances(selection.Texts, budget, titles);
        List<ChapterText> sent = [];
        List<ChapterIdentifier> leftOut = [.. selection.LeftOutChapters];
        List<ChapterIdentifier> truncated = [.. selection.TruncatedChapters];
        foreach (var chapter in selection.Texts)
        {
            if (chapter.Kind == ChapterKind.Text)
            {
                sent.Add(chapter);
                continue;
            }

            var allowed = PdfExcerpt.Cut(chapter.Text.Value, allowances[chapter.Id]);
            if (PdfExcerpt.IsBlank(allowed))
            {
                leftOut.Add(chapter.Id);
                truncated.Remove(chapter.Id);
                continue;
            }

            if (allowed.Length < chapter.Text.Value.Length && !truncated.Contains(chapter.Id))
            {
                truncated.Add(chapter.Id);
            }

            sent.Add(chapter with { Text = ChapterBody.From(allowed) });
        }

        return new ChapterTextSelection(sent, InVersionOrder(version, leftOut), InVersionOrder(version, truncated));
    }

    /// <summary>
    /// How many characters of its text each PDF chapter may send out of <paramref name="budget"/>, where a PDF's share
    /// also pays for its title when <paramref name="titles"/> says so: shortest first (title and text when its share pays
    /// for the title), a PDF within an even share of what is left keeps its whole text, and the rest split what remains
    /// evenly. A PDF whose share does not hold what it pays for besides its text, or whose cut to its share would be blank,
    /// gets nothing and costs nothing, so the PDFs after it share its characters (#680).
    /// </summary>
    private static Dictionary<ChapterIdentifier, int> PdfAllowances(
        IReadOnlyList<ChapterText> texts,
        long budget,
        PdfTitles titles)
    {
        var pdfs = texts
            .Where(chapter => chapter.Kind == ChapterKind.Pdf)
            .OrderBy(chapter => SharedTitleOf(chapter, titles) + chapter.Text.Value.Length)
            .ToList();
        Dictionary<ChapterIdentifier, int> allowances = [];
        var left = budget;
        for (var index = 0; index < pdfs.Count; index++)
        {
            var share = left / (pdfs.Count - index);
            var title = SharedTitleOf(pdfs[index], titles);
            if (share <= title)
            {
                allowances[pdfs[index].Id] = 0;
                continue;
            }

            var allowance = (int)Math.Min(pdfs[index].Text.Value.Length, share - title);
            if (PdfExcerpt.IsBlank(PdfExcerpt.Cut(pdfs[index].Text.Value, allowance)))
            {
                allowances[pdfs[index].Id] = 0;
                continue;
            }

            allowances[pdfs[index].Id] = allowance;
            left -= title + allowance;
        }

        return allowances;
    }

    /// <summary>The characters of a PDF's title the fixed part pays for.</summary>
    private static long FixedTitleOf(
        ChapterText pdf,
        PdfTitles titles) => titles == PdfTitles.CountedWithTheTextChapters ? pdf.Title.Value.Length : 0;

    /// <summary>The characters of a PDF's title its own share pays for.</summary>
    private static long SharedTitleOf(
        ChapterText pdf,
        PdfTitles titles) => titles == PdfTitles.PaidFromTheirPdfsShare ? pdf.Title.Value.Length : 0;

    private static List<ChapterIdentifier> InVersionOrder(
        CourseVersion version,
        List<ChapterIdentifier> chapters) =>
        [.. version.Chapters.Select(chapter => chapter.Id).Where(chapters.Contains)];
}
