using System.Text;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentIndexing;

/// <summary>
/// #616 (D2, D3), #677: a published version's text chapters, cut into passages of at most 1,500 characters at paragraph
/// boundaries, each headed by its course and chapter title and keyed by course, version, chapter and number; never a
/// video, a PDF (not even its extracted text, which not every caller may read), a question or an answer.
/// </summary>
public class CourseContentPassagesTests
{
    private const int Limit = 1_500;
    private const string Separator = "\n\n";

    [Fact]
    public void A_text_chapter_packs_its_paragraphs_into_passages_of_at_most_1500_characters()
    {
        string[] paragraphs = [.. Enumerable.Range(1, 5).Select(number => Paragraph(number, 400))];
        var chapter = TextChapter(ChapterIdentifier.New(), "Händehygiene", string.Join(Separator, paragraphs));
        var version = PublishedWith("Hygiene 2027", chapter);

        var passages = CourseContentPassages.Of(version);

        passages.Select(passage => Body(passage.Text.Value)).ShouldBe(
        [
            string.Join(Separator, paragraphs[..3]),
            string.Join(Separator, paragraphs[3..]),
        ]);
        passages.ShouldAllBe(passage => Body(passage.Text.Value).Length <= Limit);
    }

    [Fact]
    public void A_paragraph_longer_than_the_limit_is_cut_at_whitespace()
    {
        const string word = "Abklatsch";
        const int words = 400;
        var paragraph = string.Join(' ', Enumerable.Repeat(word, words));
        var version = PublishedWith(
            "Hygiene 2027",
            TextChapter(ChapterIdentifier.New(), "Flächendesinfektion", paragraph));

        var passages = CourseContentPassages.Of(version);

        passages.Count.ShouldBeGreaterThan(1);
        passages.ShouldAllBe(passage => Body(passage.Text.Value).Length <= Limit);
        var first = Body(passages[0].Text.Value).Trim();
        first.Length.ShouldBeGreaterThan(
            Limit - 100,
            "cut at the last whitespace before the limit");
        var pieces = passages
            .Select(passage => Body(passage.Text.Value).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToList();
        pieces.ShouldAllBe(piece => piece.All(part => part == word), "no word is cut in two");
        pieces.Sum(piece => piece.Length).ShouldBe(words, "nothing is lost and nothing overlaps");
    }

    [Fact]
    public void A_cut_without_whitespace_never_splits_a_character_in_two()
    {
        var paragraph = new string('a', Limit - 1) + "\U0001F9EAb";
        var version = PublishedWith("Hygiene 2027", TextChapter(ChapterIdentifier.New(), "Laborsicherheit", paragraph));
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        var passages = CourseContentPassages.Of(version);

        passages.ShouldAllBe(passage => Body(passage.Text.Value).Length <= Limit);
        passages.ShouldAllBe(passage => strict.GetByteCount(passage.Text.Value) > 0, "every passage is valid UTF-8");
        string.Concat(passages.Select(passage => Body(passage.Text.Value))).ShouldBe(paragraph, "nothing is lost");
    }

    [Fact]
    public void A_pdf_chapter_gives_no_passage_even_when_its_text_was_extracted()
    {
        const string complete = "Zytostatika werden getrennt von anderen Arzneimitteln gelagert.";
        const string truncated = "Der Schrank trägt das Warnzeichen für giftige Stoffe.";
        var text = TextChapter(
            ChapterIdentifier.New(),
            "Händehygiene",
            "Hände vor und nach jedem Kundenkontakt desinfizieren.");
        var whole = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Complete,
            PdfText.From(complete));
        var cut = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Sicherheitsdatenblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Truncated,
            PdfText.From(truncated));
        var version = PublishedWith("Lagerung 2027", text, whole, cut);

        var passages = CourseContentPassages.Of(version);

        passages.Select(passage => passage.Key.Value).ShouldBe(
            [KeyOf(version, text, 1)],
            "only the text chapter gives passages, one for its one paragraph");
        passages.ShouldAllBe(
            passage => !passage.Text.Value.Contains(complete, StringComparison.Ordinal),
            "a PDF's text extracted whole is never indexed");
        passages.ShouldAllBe(
            passage => !passage.Text.Value.Contains(truncated, StringComparison.Ordinal),
            "a PDF's text extracted in part is never indexed");
    }

    [Fact]
    public void A_video_chapter_and_a_pdf_chapter_without_text_give_none()
    {
        var video = Chapter.OfVideo(
            ChapterIdentifier.New(),
            ChapterTitle.From("Einweisung"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.mp4"),
            VideoDuration.From(90));
        var scan = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Scan"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.NoText,
            null);
        var version = PublishedWith("Hygiene 2027", video, scan);

        CourseContentPassages.Of(version).ShouldBeEmpty();
    }

    [Fact]
    public void No_question_or_answer_text_ever_appears()
    {
        var chapter = TextChapter(
            ChapterIdentifier.New(),
            "Händehygiene",
            "Hände vor und nach jedem Kundenkontakt desinfizieren.");
        var version = PublishedWith("Hygiene 2027", chapter);
        var question = version.Questions.ShouldHaveSingleItem();

        var passages = CourseContentPassages.Of(version);

        passages.ShouldNotBeEmpty();
        passages.ShouldAllBe(passage => !passage.Text.Value.Contains(question.Text.Value, StringComparison.Ordinal));
        foreach (var option in question.Options)
        {
            passages.ShouldAllBe(passage => !passage.Text.Value.Contains(option.Text.Value, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Keys_and_headers_name_the_course_the_version_the_chapter_and_the_passage_in_chapter_order()
    {
        string[] paragraphs = [Paragraph(1, 1_000), Paragraph(2, 1_000)];
        var first = TextChapter(ChapterIdentifier.New(), "Händehygiene", string.Join(Separator, paragraphs));
        var second = TextChapter(
            ChapterIdentifier.New(),
            "Flächendesinfektion",
            "Flächen nach jeder Herstellung wischen.");
        var version = PublishedWith("Hygiene 2027", first, second);

        var passages = CourseContentPassages.Of(version);

        passages.Select(passage => passage.Key.Value).ShouldBe(
        [
            KeyOf(version, first, 1),
            KeyOf(version, first, 2),
            KeyOf(version, second, 1),
        ]);
        var prefix = $"course/{version.Course.Value:N}/";
        passages.ShouldAllBe(passage => passage.Key.Value.StartsWith(prefix, StringComparison.Ordinal));
        passages.Select(passage => passage.Text.Value).ShouldBe(
        [
            $"Hygiene 2027 — Händehygiene{Separator}{paragraphs[0]}",
            $"Hygiene 2027 — Händehygiene{Separator}{paragraphs[1]}",
            $"Hygiene 2027 — Flächendesinfektion{Separator}Flächen nach jeder Herstellung wischen.",
        ]);
    }

    [Fact]
    public void The_same_version_gives_equal_passages_twice()
    {
        var paragraphs = Enumerable.Range(1, 6).Select(number => Paragraph(number, 700));
        var text = TextChapter(ChapterIdentifier.New(), "Händehygiene", string.Join(Separator, paragraphs));
        var pdf = Chapter.OfPdf(
            ChapterIdentifier.New(),
            ChapterTitle.From("Merkblatt"),
            BlobReference.From($"chapters/{Guid.CreateVersion7()}.pdf"),
            PdfTextExtraction.Truncated,
            PdfText.From("Zytostatika werden getrennt gelagert."));
        var version = PublishedWith("Hygiene 2027", text, pdf);

        var once = CourseContentPassages.Of(version);
        var twice = CourseContentPassages.Of(version);

        once.ShouldNotBeEmpty();
        twice.ShouldBe(once);
    }

    private static string KeyOf(
        CourseVersion version,
        Chapter chapter,
        int number) =>
        $"course/{version.Course.Value:N}/version/{version.Id.Value:N}/chapter/{chapter.Id.Value:N}/{number}";

    /// <summary>A passage's text without its header line and the blank line after it.</summary>
    private static string Body(string text) =>
        text[(text.IndexOf(Separator, StringComparison.Ordinal) + Separator.Length)..];

    /// <summary>A paragraph of whole words, about <paramref name="length"/> characters, named by its number.</summary>
    private static string Paragraph(
        int number,
        int length)
    {
        List<string> words = [$"Absatz{number}"];
        while (words.Sum(word => word.Length + 1) + 7 < length)
        {
            words.Add($"wort{number:D2}");
        }

        return string.Join(' ', words);
    }
}
