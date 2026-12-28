using System.Text;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// Cuts a course version into the passages to index (#616 D2, D3, amended by #677): the text chapters' Markdown, in
/// chapter order, packed paragraph by paragraph into pieces of at most <see cref="Limit"/> characters; never a video, a
/// PDF (not even its extracted text, which not every caller may read), a question or an answer. Pure: the same version
/// gives the same passages.
/// </summary>
public static class CourseContentPassages
{
    /// <summary>The most characters a passage's piece holds, its header not counted.</summary>
    public const int Limit = 1_500;

    /// <summary>
    /// The only kind of chapter that gives passages and that a search serves a passage of (#677): a text chapter, which
    /// every signed-in user may read once its version is published. An allow-list, so a PDF chapter gives none whatever
    /// its extraction, and a PDF passage stored before, or a kind added later, is never served.
    /// </summary>
    public const ChapterKind IndexedKind = ChapterKind.Text;

    private const string ParagraphSeparator = "\n\n";

    public static IReadOnlyList<CourseContentPassage> Of(CourseVersion version)
    {
        Ensure.That(version).IsNotNull();
        List<CourseContentPassage> passages = [];
        foreach (var chapter in version.Chapters)
        {
            var text = TextOf(chapter);
            if (text is null) continue;

            var header = $"{version.Title.Value} — {chapter.Title.Value}";
            var number = 0;
            foreach (var piece in Pieces(text))
            {
                number++;
                var key = PassageKey.From(
                    $"course/{version.Course.Value:N}/version/{version.Id.Value:N}/chapter/{chapter.Id.Value:N}/{number}");
                var passage = new CourseContentPassage(key, PassageText.From($"{header}{ParagraphSeparator}{piece}"));
                passages.Add(passage);
            }
        }

        return passages;
    }

    private static string? TextOf(Chapter chapter) => chapter.Kind == IndexedKind ? chapter.Text?.Value : null;

    private static List<string> Pieces(string text)
    {
        List<string> pieces = [];
        var current = new StringBuilder();
        foreach (var paragraph in Paragraphs(text))
        {
            var rest = paragraph;
            while (rest.Length > Limit)
            {
                Flush(current, pieces);
                var cut = CutAt(rest);
                var piece = rest[..cut].TrimEnd();
                if (piece.Length > 0)
                {
                    pieces.Add(piece);
                }

                rest = rest[cut..].TrimStart();
            }

            if (rest.Length == 0) continue;
            if (current.Length > 0 && current.Length + ParagraphSeparator.Length + rest.Length > Limit)
            {
                Flush(current, pieces);
            }

            if (current.Length > 0)
            {
                current.Append(ParagraphSeparator);
            }

            current.Append(rest);
        }

        Flush(current, pieces);
        return pieces;
    }

    /// <summary>The paragraphs of a text, split at blank lines; a blank paragraph is dropped.</summary>
    private static List<string> Paragraphs(string text)
    {
        List<string> paragraphs = [];
        List<string> lines = [];
        foreach (var line in text.Split('\n'))
        {
            var content = line.TrimEnd('\r');
            if (!string.IsNullOrWhiteSpace(content))
            {
                lines.Add(content);
                continue;
            }

            Close(lines, paragraphs);
        }

        Close(lines, paragraphs);
        return paragraphs;
    }

    private static void Close(
        List<string> lines,
        List<string> paragraphs)
    {
        if (lines.Count == 0) return;

        paragraphs.Add(string.Join('\n', lines));
        lines.Clear();
    }

    /// <summary>
    /// Where a too-long paragraph is cut: at the last whitespace before the limit, at the limit without one, one character
    /// earlier when the limit falls inside a surrogate pair, so a cut never leaves half a character in either passage.
    /// </summary>
    private static int CutAt(string paragraph)
    {
        for (var index = Limit; index > 0; index--)
        {
            if (char.IsWhiteSpace(paragraph[index])) return index;
        }

        return char.IsSurrogatePair(paragraph[Limit - 1], paragraph[Limit]) ? Limit - 1 : Limit;
    }

    private static void Flush(
        StringBuilder current,
        List<string> pieces)
    {
        if (current.Length == 0) return;

        pieces.Add(current.ToString());
        current.Clear();
    }
}
