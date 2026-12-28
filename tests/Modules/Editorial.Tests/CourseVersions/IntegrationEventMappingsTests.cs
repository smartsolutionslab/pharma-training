using System.Text;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Wolverine.Runtime.Serialization;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.QuestionDrafts;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// A published version is announced twice (story E6): to every module as the course with its chapters and without a
/// single question, and to Assessment alone as its test, with every question and its solutions.
/// </summary>
public class IntegrationEventMappingsTests
{
    private static readonly string[] SolutionProperties = ["questions", "options", "answerOptions", "isCorrect", "correct", "correctness"];

    private static readonly string[] QuestionAndAnswerTexts =
    [
        "Welche Temperatur gilt im Kühlschrank?",
        "Welche Temperatur",
        "2 bis 8 °C",
        "12 bis 15 °C",
        "Was gehört zur Kühlkette?",
        "Lieferung",
        "Lagerung",
        "Verkaufsraum",
    ];

    [Fact]
    public void A_published_version_is_announced_with_its_chapters_in_order_and_their_kinds_durations_and_validity()
    {
        var version = PublishedWithEveryKind(out var text, out var pdf, out var video);

        var announced = version.ToCourseVersionPublishedV1();

        announced.CourseId.ShouldBe(version.Course.Value);
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        announced.VersionNumber.ShouldBe(1);
        announced.Title.ShouldBe("Kühlkette 2027");
        announced.ValidityMonths.ShouldBe(24);
        announced.Chapters.Select(chapter => chapter.ChapterId).ShouldBe([text.Value, pdf.Value, video.Value]);
        announced.Chapters.Select(chapter => chapter.Position).ShouldBe([1, 2, 3]);
        announced.Chapters.Select(chapter => chapter.Title).ShouldBe(["Grundlagen", "Merkblatt", "Praxis"]);
        announced.Chapters.Select(chapter => chapter.Kind).ShouldBe([ChapterKindV1.Text, ChapterKindV1.Pdf, ChapterKindV1.Video]);
        announced.Chapters.Select(chapter => chapter.VideoDurationSeconds).ShouldBe([null, null, 754]);
        announced.Chapters.Select(chapter => chapter.Text).ShouldBe(["# Grundlagen", null, null]);
        announced.Chapters.Select(chapter => chapter.File).ShouldBe([null, "courses/kuehlkette/merkblatt.pdf", "courses/kuehlkette/praxis.mp4"]);
    }

    /// <summary>The issue's first "done when": the questions with their solutions go to Assessment only, never with the course.</summary>
    [Fact]
    public void The_course_version_event_carries_no_question_and_no_answer_correctness()
    {
        var version = PublishedWithEveryKind(out _, out _, out _);

        // An unpublished event's Metadata throws when read; this fills a test copy only, as the unit of work would.
        var announced = version.ToCourseVersionPublishedV1() with
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()),
        };
        var json = JsonSerializer.Serialize(announced, JsonSerializerOptions.Web);

        var (names, values) = Read(json);
        names.Where(name => SolutionProperties.Contains(name, StringComparer.OrdinalIgnoreCase)).ShouldBeEmpty(json);

        // The values as read back, not the raw JSON, whose encoder escapes "°" and "ü".
        foreach (var said in QuestionAndAnswerTexts)
        {
            values.ShouldNotContain(value => value.Contains(said, StringComparison.Ordinal), json);
        }
    }

    [Fact]
    public void A_published_version_is_announced_to_assessment_with_every_question_its_solutions_and_three_attempts()
    {
        var version = PublishedWithEveryKind(out var text, out _, out var video);
        var stored = version.Questions;

        var announced = version.ToTestDefinitionPublishedV1();

        announced.CourseId.ShouldBe(version.Course.Value);
        announced.CourseVersionId.ShouldBe(version.Id.Value);
        announced.PassingScorePercent.ShouldBe(70);
        announced.MaxAttempts.ShouldBe(3);
        announced.Questions.Select(question => question.QuestionId).ShouldBe([stored[0].Id.Value, stored[1].Id.Value]);
        announced.Questions.Select(question => question.ChapterId).ShouldBe([text.Value, video.Value]);
        announced.Questions.Select(question => question.Type).ShouldBe([QuestionTypeV1.SingleChoice, QuestionTypeV1.MultipleChoice]);
        announced.Questions.Select(question => question.Text).ShouldBe(["Welche Temperatur gilt im Kühlschrank?", "Was gehört zur Kühlkette?"]);

        var single = announced.Questions[0].Options;
        single.Select(option => option.AnswerOptionId).ShouldBe([.. stored[0].Options.Select(option => option.Id.Value)]);
        single.Select(option => option.Text).ShouldBe(["2 bis 8 °C", "12 bis 15 °C"]);
        single.Select(option => option.IsCorrect).ShouldBe([true, false]);

        var multiple = announced.Questions[1].Options;
        multiple.Select(option => option.AnswerOptionId).ShouldBe([.. stored[1].Options.Select(option => option.Id.Value)]);
        multiple.Select(option => option.Text).ShouldBe(["Lieferung", "Lagerung", "Verkaufsraum"]);
        multiple.Select(option => option.IsCorrect).ShouldBe([true, true, false]);
    }

    /// <summary>
    /// #41: Learning signs only for its own container, so Editorial releases each PDF and video chapter's file with a read
    /// URL it signed on its own blob, which Learning copies from; in chapter order, each with the URL's expiry.
    /// </summary>
    [Fact]
    public void ChapterFilesReleasedV1_lists_each_pdf_and_video_chapter_with_its_read_url_and_expiry()
    {
        var version = PublishedWithEveryKind(out _, out var pdf, out var video);
        var pdfUrl = new BlobUrl(
            new Uri("https://blobs.example/editorial-blobs/courses/kuehlkette/merkblatt.pdf?sp=r&sig=pdf"),
            new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero));
        var videoUrl = new BlobUrl(
            new Uri("https://blobs.example/editorial-blobs/courses/kuehlkette/praxis.mp4?sp=r&sig=video"),
            new DateTimeOffset(2027, 3, 1, 9, 14, 59, TimeSpan.Zero));
        Dictionary<ChapterIdentifier, BlobUrl> readUrls = new() { [video] = videoUrl, [pdf] = pdfUrl };

        var released = version.ToChapterFileReleasesV1(readUrls).ShouldHaveSingleItem();

        released.CourseVersionId.ShouldBe(version.Id.Value);
        IReadOnlyList<ReleasedChapterFileV1> expected =
        [
            new ReleasedChapterFileV1(pdf.Value, ChapterKindV1.Pdf, pdfUrl.Url, pdfUrl.ExpiresAt),
            new ReleasedChapterFileV1(video.Value, ChapterKindV1.Video, videoUrl.Url, videoUrl.ExpiresAt),
        ];
        released.Files.ShouldBe(expected);
    }

    [Fact]
    public void ChapterFilesReleasedV1_leaves_out_text_chapters()
    {
        var version = PublishedWithEveryKind(out var text, out var pdf, out var video);
        var expiresAt = new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero);
        Dictionary<ChapterIdentifier, BlobUrl> readUrls = new()
        {
            [pdf] = new BlobUrl(new Uri("https://blobs.example/editorial-blobs/merkblatt.pdf?sig=pdf"), expiresAt),
            [video] = new BlobUrl(new Uri("https://blobs.example/editorial-blobs/praxis.mp4?sig=video"), expiresAt),
        };

        var released = version.ToChapterFileReleasesV1(readUrls).ShouldHaveSingleItem();

        released.Files.Select(file => file.ChapterId).ShouldBe([pdf.Value, video.Value]);
        released.Files.ShouldNotContain(file => file.ChapterId == text.Value);
        released.Files.Select(file => file.Kind).ShouldNotContain(ChapterKindV1.Text);
    }

    /// <summary>
    /// #554: a release carries at most twenty files, so the fullest one (twenty files, each with a 2 KB read URL and the
    /// latest expiry) stays below 64 KiB, a quarter of Service Bus Standard's 256 KB, however many PDF or video chapters
    /// the version has; past twenty they go out across several releases, in chapter order, each chapter once.
    /// </summary>
    [Fact]
    public void The_fullest_file_release_serializes_below_64_KiB_however_many_files_the_version_has()
    {
        var version = DraftWithPdfs(301, out var pdfs);
        var readUrls = pdfs.ToDictionary(
            pdf => pdf,
            pdf => new BlobUrl(TwoKilobyteUrl(version, pdf), DateTimeOffset.MaxValue));

        var releases = version.ToChapterFileReleasesV1(readUrls);

        releases.Count.ShouldBe(16);
        releases.ShouldAllBe(release => release.CourseVersionId == version.Id.Value && release.Files.Count <= 20);
        releases.SelectMany(release => release.Files).Select(file => file.ChapterId).ShouldBe(pdfs.Select(pdf => pdf.Value));
        var sizes = releases.Select(release => Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(
            release with { Metadata = new EventMetadata(Guid.CreateVersion7(), DateTimeOffset.MaxValue) },
            SystemTextJsonSerializer.DefaultOptions()))).ToList();
        sizes.Max().ShouldBeGreaterThan(20 * 2048, "every URL of the fullest release is on the wire");
        sizes.ShouldAllBe(size => size < 64 * 1024);
    }

    [Fact]
    public void A_version_without_pdf_or_video_chapters_has_no_file_release()
    {
        var version = DraftWithPdfs(0, out _);

        version.ToChapterFileReleasesV1(new Dictionary<ChapterIdentifier, BlobUrl>()).ShouldBeEmpty();
    }

    /// <summary>A released file Learning could not copy is a bug of the publish, not a message to send without it.</summary>
    [Fact]
    public void A_file_chapter_without_a_signed_url_is_refused()
    {
        var version = PublishedWithEveryKind(out _, out var pdf, out _);
        Dictionary<ChapterIdentifier, BlobUrl> onlyThePdf = new()
        {
            [pdf] = new BlobUrl(
                new Uri("https://blobs.example/editorial-blobs/merkblatt.pdf?sig=pdf"),
                new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero)),
        };

        Should.Throw<GuardException>(() => version.ToChapterFileReleasesV1(onlyThePdf));
    }

    /// <summary>#547: the content document holds the chapters exactly as V1 carries them, in order, with their text.</summary>
    [Fact]
    public void The_content_document_holds_every_chapter_in_order_with_its_text_kind_duration_and_file()
    {
        var version = PublishedWithEveryKind(out var text, out var pdf, out var video);

        var content = version.ToCourseVersionContentV1();

        content.CourseVersionId.ShouldBe(version.Id.Value);
        content.Chapters.Select(chapter => chapter.ChapterId).ShouldBe([text.Value, pdf.Value, video.Value]);
        content.Chapters.Select(chapter => chapter.Position).ShouldBe([1, 2, 3]);
        content.Chapters.Select(chapter => chapter.Title).ShouldBe(["Grundlagen", "Merkblatt", "Praxis"]);
        content.Chapters.Select(chapter => chapter.Kind).ShouldBe([ChapterKindV1.Text, ChapterKindV1.Pdf, ChapterKindV1.Video]);
        content.Chapters.Select(chapter => chapter.VideoDurationSeconds).ShouldBe([null, null, 754]);
        content.Chapters.Select(chapter => chapter.Text).ShouldBe(["# Grundlagen", null, null]);
        content.Chapters.Select(chapter => chapter.File).ShouldBe([null, "courses/kuehlkette/merkblatt.pdf", "courses/kuehlkette/praxis.mp4"]);
        content.Chapters.ShouldBe(version.ToCourseVersionPublishedV1().Chapters);
    }

    /// <summary>#547: V3 is V1 without its chapters, plus the description and the claim check it is given.</summary>
    [Fact]
    public void V3_carries_v1s_fields_the_description_and_the_given_claim_check()
    {
        var version = PublishedWithEveryKind(out _, out _, out _);
        var uri = new Uri($"https://blobs.example/editorial-blobs/course-versions/{version.Id.Value:D}/published/content-{new string('a', 64)}.json?sp=r&sig=content");
        var release = new ContentReleaseV1(
            new string('a', 64),
            uri,
            new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero));
        var first = version.ToCourseVersionPublishedV1();

        var announced = version.ToCourseVersionPublishedV3(release);

        announced.CourseId.ShouldBe(first.CourseId);
        announced.CourseVersionId.ShouldBe(first.CourseVersionId);
        announced.VersionNumber.ShouldBe(first.VersionNumber);
        announced.Title.ShouldBe("Kühlkette 2027");
        announced.ValidityMonths.ShouldBe(24);
        announced.Description.ShouldBe(CourseVersionBuilder.DefaultDescription.Value);
        announced.Content.ShouldBe(release);
    }

    /// <summary>#547: on the wire V3 holds no chapter and no chapter's text, only the claim check.</summary>
    [Fact]
    public void V3_carries_no_chapter_and_no_chapter_text()
    {
        var version = PublishedWithEveryKind(out _, out _, out _);
        var release = new ContentReleaseV1(
            new string('b', 64),
            new Uri("https://blobs.example/editorial-blobs/content.json?sp=r&sig=content"),
            new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero));

        // An unpublished event's Metadata throws when read; this fills a test copy only, as the unit of work would.
        var announced = version.ToCourseVersionPublishedV3(release) with
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()),
        };
        var json = JsonSerializer.Serialize(announced, JsonSerializerOptions.Web);

        var (names, values) = Read(json);
        names.ShouldNotContain("chapters", json);
        values.ShouldNotContain(value => value.Contains("# Grundlagen", StringComparison.Ordinal), json);
        values.ShouldNotContain("courses/kuehlkette/merkblatt.pdf", json);
    }

    /// <summary>
    /// #547: the test definition document holds every question with its options and solutions, in order, exactly as test
    /// definition V1 carries them.
    /// </summary>
    [Fact]
    public void The_test_definition_document_holds_every_question_with_its_options_and_solutions()
    {
        var version = PublishedWithEveryKind(out var text, out _, out var video);
        var first = version.ToTestDefinitionPublishedV1();

        var document = version.ToTestDefinitionContentV1();

        document.CourseVersionId.ShouldBe(version.Id.Value);
        document.Questions.Select(question => question.QuestionId).ShouldBe([version.Questions[0].Id.Value, version.Questions[1].Id.Value]);
        document.Questions.Select(question => question.ChapterId).ShouldBe([text.Value, video.Value]);
        document.Questions.Select(question => question.Type).ShouldBe([QuestionTypeV1.SingleChoice, QuestionTypeV1.MultipleChoice]);
        document.Questions.Select(question => question.Text).ShouldBe(["Welche Temperatur gilt im Kühlschrank?", "Was gehört zur Kühlkette?"]);
        document.Questions[0].Options.Select(option => option.IsCorrect).ShouldBe([true, false]);
        document.Questions[1].Options.Select(option => option.IsCorrect).ShouldBe([true, true, false]);
        ContentDocuments.Serialize(document).ShouldBe(ContentDocuments.Serialize(new TestDefinitionContentV1(
            first.CourseVersionId,
            first.Questions)));
    }

    /// <summary>#547: test definition V2 is test definition V1 without its questions, plus the claim check it is given.</summary>
    [Fact]
    public void Test_definition_v2_carries_v1s_fields_and_the_given_claim_check()
    {
        var version = PublishedWithEveryKind(out _, out _, out _);
        var uri = new Uri($"https://blobs.example/editorial-blobs/course-versions/{version.Id.Value:D}/published/test-definition-{new string('d', 64)}.json?sp=r&sig=test");
        var release = new ContentReleaseV1(
            new string('d', 64),
            uri,
            new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero));
        var first = version.ToTestDefinitionPublishedV1();

        var announced = version.ToTestDefinitionPublishedV2(release);

        announced.CourseId.ShouldBe(first.CourseId);
        announced.CourseVersionId.ShouldBe(first.CourseVersionId);
        announced.PassingScorePercent.ShouldBe(70);
        announced.MaxAttempts.ShouldBe(3);
        announced.Questions.ShouldBe(release);
    }

    /// <summary>#547: on the wire test definition V2 holds no question, option or solution, only the claim check.</summary>
    [Fact]
    public void Test_definition_v2_carries_no_question_text_or_solution()
    {
        var version = PublishedWithEveryKind(out _, out _, out _);
        var release = new ContentReleaseV1(
            new string('e', 64),
            new Uri("https://blobs.example/editorial-blobs/test-definition.json?sp=r&sig=test"),
            new DateTimeOffset(2027, 3, 1, 9, 15, 0, TimeSpan.Zero));

        // An unpublished event's Metadata throws when read; this fills a test copy only, as the unit of work would.
        var announced = version.ToTestDefinitionPublishedV2(release) with
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()),
        };
        var json = JsonSerializer.Serialize(announced, JsonSerializerOptions.Web);

        var (names, values) = Read(json);
        names.ShouldNotContain(name => SolutionProperties.Contains(name) && name != "questions", json);
        names.ShouldNotContain("text", json);
        values.ShouldNotContain(
            value => QuestionAndAnswerTexts.Any(text => value.Contains(text, StringComparison.Ordinal)),
            json);
    }

    /// <summary>docs/domain/README.md: "höchstens 3 Versuche", later perhaps configurable; fixed for MVP 1.</summary>
    [Fact]
    public void The_maximum_of_attempts_is_three() =>
        EditorialIntegrationEventMappings.MaxAttempts.ShouldBe(3);

    /// <summary>
    /// A published first version with a text, a PDF and a video chapter, in that order, and two approved questions, as
    /// many as its blueprint asks: a single choice on the text chapter and a multiple choice on the video.
    /// </summary>
    /// <summary>A draft with a text chapter, then the given number of PDF chapters.</summary>
    private static CourseVersion DraftWithPdfs(
        int count,
        out List<ChapterIdentifier> pdfs)
    {
        var version = CourseVersion.DraftFirst(
            CourseVersionIdentifier.New(),
            CourseIdentifier.New(),
            CourseTitle.From("Kühlkette 2027"),
            Author);
        (version.AddChapter(Chapter.OfText(
            ChapterIdentifier.New(),
            ChapterTitle.From("Grundlagen"),
            MarkdownText.From("# Grundlagen"))) is ChapterIdentifier).ShouldBeTrue();
        pdfs = [];
        for (var index = 0; index < count; index++)
        {
            var pdf = ChapterIdentifier.New();
            pdfs.Add(pdf);
            (version.AddChapter(Chapter.OfPdf(
                pdf,
                ChapterTitle.From($"Merkblatt {index + 1}"),
                BlobReference.From($"course-versions/{version.Id.Value:D}/{pdf.Value:D}.pdf"),
                PdfTextExtraction.NoText,
                null)) is ChapterIdentifier).ShouldBeTrue();
        }

        return version;
    }

    /// <summary>A read URL on the chapter's file in the shape Editorial signs, padded to 2048 characters.</summary>
    private static Uri TwoKilobyteUrl(
        CourseVersion version,
        ChapterIdentifier chapter)
    {
        var prefix = $"https://probeaccount.blob.core.windows.net/editorial/course-versions/{version.Id.Value:D}/{chapter.Value:D}.pdf?sp=r&rsct=application%2Fpdf&rscd=inline&sig=";
        return new Uri(prefix + new string('A', 2048 - prefix.Length));
    }

    private static CourseVersion PublishedWithEveryKind(
        out ChapterIdentifier text,
        out ChapterIdentifier pdf,
        out ChapterIdentifier video)
    {
        var version = CourseVersion.DraftFirst(
            CourseVersionIdentifier.New(),
            CourseIdentifier.New(),
            CourseTitle.From("Kühlkette 2027"),
            Author);
        text = ChapterIdentifier.New();
        pdf = ChapterIdentifier.New();
        video = ChapterIdentifier.New();
        (version.AddChapter(Chapter.OfText(
            text,
            ChapterTitle.From("Grundlagen"),
            MarkdownText.From("# Grundlagen"))) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(Chapter.OfPdf(
            pdf,
            ChapterTitle.From("Merkblatt"),
            BlobReference.From("courses/kuehlkette/merkblatt.pdf"),
            PdfTextExtraction.NoText,
            null)) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(Chapter.OfVideo(
            video,
            ChapterTitle.From("Praxis"),
            BlobReference.From("courses/kuehlkette/praxis.mp4"),
            VideoDuration.From(754))) is ChapterIdentifier).ShouldBeTrue();
        (version.SetBlueprint(
            new TestBlueprint(QuestionCount.From(2), ScorePercent.From(70), RecurrenceInterval.From(24)),
            Author) is Unit).ShouldBeTrue();

        var temperature = version.AddQuestion(
            QuestionIdentifier.New(),
            Drafted(
                text,
                "Welche Temperatur gilt im Kühlschrank?",
                QuestionType.SingleChoice,
                ("2 bis 8 °C", true),
                ("12 bis 15 °C", false)),
            AnswerOptionIdentifier.New).ShouldSucceed();
        var chain = version.AddQuestion(
            QuestionIdentifier.New(),
            Drafted(
                video,
                "Was gehört zur Kühlkette?",
                QuestionType.MultipleChoice,
                ("Lieferung", true),
                ("Lagerung", true),
                ("Verkaufsraum", false)),
            AnswerOptionIdentifier.New).ShouldSucceed();
        (version.ApproveQuestion(temperature, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.ApproveQuestion(chain, Author, AuthorsName, Now) is Unit).ShouldBeTrue();
        (version.Describe(CourseVersionBuilder.DefaultDescription) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        return version;
    }

    /// <summary>Every property name and every string value anywhere in the JSON.</summary>
    private static (List<string> Names, List<string> Values) Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        List<string> names = [];
        List<string> values = [];
        Collect(document.RootElement, names, values);
        return (names, values);
    }

    private static void Collect(
        JsonElement element,
        List<string> names,
        List<string> values)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                names.Add(property.Name);
                Collect(property.Value, names, values);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Collect(item, names, values);
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            values.Add(element.GetString() ?? string.Empty);
        }
    }
}
