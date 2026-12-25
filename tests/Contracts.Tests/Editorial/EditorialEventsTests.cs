using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Editorial;

public class EditorialEventsTests
{
    [Fact]
    public void CourseVersionPublishedV1_survives_the_wire()
    {
        IReadOnlyList<CourseChapterV1> chapters =
        [
            new CourseChapterV1(
                Guid.CreateVersion7(),
                1,
                "Grundlagen",
                ChapterKindV1.Text,
                null,
                "# Grundlagen\n\nHände waschen.",
                null),
            new CourseChapterV1(
                Guid.CreateVersion7(),
                2,
                "Praxis",
                ChapterKindV1.Video,
                754,
                null,
                "courses/hygiene/v3/praxis.mp4"),
        ];
        var published = new CourseVersionPublishedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            3,
            "Hygiene in der Apotheke",
            24,
            chapters);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"kind\":\"Video\"", Case.Sensitive);
    }

    [Fact]
    public void TestDefinitionPublishedV1_survives_the_wire()
    {
        IReadOnlyList<AnswerOptionV1> options =
        [
            new AnswerOptionV1(Guid.CreateVersion7(), "30 Sekunden", true),
            new AnswerOptionV1(Guid.CreateVersion7(), "3 Sekunden", false),
        ];
        IReadOnlyList<AnswerOptionV1> answerOptions =
        [
            new AnswerOptionV1(Guid.CreateVersion7(), "Fingerkuppen", true),
            new AnswerOptionV1(Guid.CreateVersion7(), "Daumen", true),
            new AnswerOptionV1(Guid.CreateVersion7(), "Ellenbogen", false),
        ];
        IReadOnlyList<TestQuestionV1> questions =
        [
            new TestQuestionV1(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                QuestionTypeV1.SingleChoice,
                "Wie lange wäscht man die Hände?",
                options),
            new TestQuestionV1(
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                QuestionTypeV1.MultipleChoice,
                "Was gehört zur Händedesinfektion?",
                answerOptions),
        ];
        var published = new TestDefinitionPublishedV1(Guid.CreateVersion7(), Guid.CreateVersion7(), 80, 3, questions);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"type\":\"MultipleChoice\"", Case.Sensitive);
    }

    /// <summary>
    /// Questions and their solutions go to Assessment only (docs/domain/README.md): the course's announcement has no
    /// place for one, at any depth.
    /// </summary>
    [Fact]
    public void CourseVersionPublishedV1_cannot_carry_a_question_or_its_solution()
    {
        List<Type> types = [];
        List<string> parameters = [];
        Walk(typeof(CourseVersionPublishedV1), types, parameters);

        types.ShouldNotContain(typeof(TestQuestionV1));
        types.ShouldNotContain(typeof(AnswerOptionV1));
        types.ShouldNotContain(typeof(QuestionTypeV1));
        parameters.ShouldNotContain("IsCorrect");
        parameters.ShouldNotContain("Questions");
        parameters.ShouldNotContain("Options");
    }

    [Fact]
    public void CourseVersionRetiredV1_survives_the_wire()
    {
        Wire.ShouldSurviveTheWire(new CourseVersionRetiredV1(Guid.CreateVersion7(), Guid.CreateVersion7()));
    }

    [Fact]
    public void ChapterFilesReleasedV1_survives_the_wire()
    {
        IReadOnlyList<ReleasedChapterFileV1> files =
        [
            new ReleasedChapterFileV1(
                Guid.CreateVersion7(),
                ChapterKindV1.Pdf,
                new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/handout.pdf?sp=r&rsct=application%2Fpdf&rscd=inline&sig=fake"),
                new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1))),
            new ReleasedChapterFileV1(
                Guid.CreateVersion7(),
                ChapterKindV1.Video,
                new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/praxis.mp4?sp=r&rsct=video%2Fmp4&rscd=inline&sig=fake"),
                new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1))),
        ];
        var released = new ChapterFilesReleasedV1(Guid.CreateVersion7(), files);

        var json = Wire.ShouldSurviveTheWire(released);

        json.ShouldContain("rsct=application%2Fpdf", Case.Sensitive);
    }

    [Fact]
    public void ReleasedChapterFileV1_carries_the_kind_by_name()
    {
        IReadOnlyList<ReleasedChapterFileV1> files =
        [
            new ReleasedChapterFileV1(
                Guid.CreateVersion7(),
                ChapterKindV1.Video,
                new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/praxis.mp4?sp=r&sig=fake"),
                new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1))),
        ];
        var released = new ChapterFilesReleasedV1(Guid.CreateVersion7(), files);

        var json = Wire.ShouldSurviveTheWire(released);

        json.ShouldContain("\"kind\":\"Video\"", Case.Sensitive);
    }

    /// <summary>
    /// #503: V1 stays as it was published ("never edit a published event; add V2 beside it"), so Learning and
    /// Certification, which still consume it, read it unchanged.
    /// </summary>
    [Fact]
    public void CourseVersionPublishedV1_keeps_its_published_shape()
    {
        Parameters(typeof(CourseVersionPublishedV1)).ShouldBe(
            ["CourseId:Guid", "CourseVersionId:Guid", "VersionNumber:Int32", "Title:String", "ValidityMonths:Int32", "Chapters:IReadOnlyList`1"],
            ignoreOrder: false);
    }

    /// <summary>#503: V2 is V1's payload, in V1's order, with the course's description after it.</summary>
    [Fact]
    public void CourseVersionPublishedV2_is_V1_with_the_description_after_it()
    {
        Parameters(typeof(CourseVersionPublishedV2)).ShouldBe(
            [.. Parameters(typeof(CourseVersionPublishedV1)), "Description:String"],
            ignoreOrder: false);
        typeof(CourseVersionPublishedV2).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeTrue();
        typeof(CourseVersionPublishedV2).IsSealed.ShouldBeTrue();
    }

    [Fact]
    public void CourseVersionPublishedV2_survives_the_wire_with_its_description()
    {
        IReadOnlyList<CourseChapterV1> chapters =
        [
            new CourseChapterV1(
                Guid.CreateVersion7(),
                1,
                "Grundlagen",
                ChapterKindV1.Text,
                null,
                "# Grundlagen\n\nHände waschen.",
                null),
        ];
        var published = new CourseVersionPublishedV2(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            3,
            "Hygiene in der Apotheke",
            24,
            chapters,
            "Was die Apotheke täglich für saubere Hände tut.\nZwei Absätze sind erlaubt.");

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"description\":\"Was die Apotheke", Case.Sensitive);
    }

    /// <summary>#503: a version published before descriptions existed is republished with none.</summary>
    [Fact]
    public void CourseVersionPublishedV2_carries_a_missing_description_as_null()
    {
        var published = new CourseVersionPublishedV2(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1,
            "Hygiene",
            24,
            [],
            null);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"description\":null", Case.Sensitive);
        JsonSerializer.Deserialize<CourseVersionPublishedV2>(
            json,
            Wire.Options).ShouldNotBeNull().Description.ShouldBeNull();
    }

    /// <summary>V2 is an announcement like V1: questions and their solutions go to Assessment only, at any depth.</summary>
    [Fact]
    public void CourseVersionPublishedV2_cannot_carry_a_question_or_its_solution()
    {
        List<Type> types = [];
        List<string> parameters = [];
        Walk(typeof(CourseVersionPublishedV2), types, parameters);

        types.ShouldNotContain(typeof(TestQuestionV1));
        types.ShouldNotContain(typeof(AnswerOptionV1));
        types.ShouldNotContain(typeof(QuestionTypeV1));
        parameters.ShouldNotContain("IsCorrect");
        parameters.ShouldNotContain("Questions");
        parameters.ShouldNotContain("Options");
    }

    [Fact]
    public void CourseThumbnailReleasedV1_survives_the_wire()
    {
        var released = new CourseThumbnailReleasedV1(
            Guid.CreateVersion7(),
            ThumbnailTypeV1.Webp,
            new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/0193/thumbnails/0194.webp?sp=r&rsct=image%2Fwebp&rscd=attachment&sig=fake"),
            new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1)));

        var json = Wire.ShouldSurviveTheWire(released);

        json.ShouldContain("rscd=attachment", Case.Sensitive);
        typeof(CourseThumbnailReleasedV1).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeTrue();
        typeof(CourseThumbnailReleasedV1).IsSealed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Png")]
    [InlineData("Jpeg")]
    [InlineData("Webp")]
    public void CourseThumbnailReleasedV1_carries_the_type_by_name(string name)
    {
        var released = new CourseThumbnailReleasedV1(
            Guid.CreateVersion7(),
            Enum.Parse<ThumbnailTypeV1>(name),
            new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/thumbnail?sp=r&sig=fake"),
            new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1)));

        var json = Wire.ShouldSurviveTheWire(released);

        json.ShouldContain($"\"type\":\"{name}\"", Case.Sensitive);
    }

    /// <summary>The three types the editor may upload, numbered from 1 so that a missing value is none of them.</summary>
    [Fact]
    public void ThumbnailTypeV1_names_png_jpeg_and_webp_from_one()
    {
        Enum.GetValues<ThumbnailTypeV1>().Select(type => (Name: type.ToString(), Value: (int)type)).ShouldBe(
            [("Png", 1), ("Jpeg", 2), ("Webp", 3)],
            ignoreOrder: false);
    }

    /// <summary>The release's parameters, pinned: an id, the type, a bearer URL and its expiry, nothing else.</summary>
    [Fact]
    public void CourseThumbnailReleasedV1_carries_the_version_the_type_the_read_url_and_its_expiry()
    {
        Parameters(typeof(CourseThumbnailReleasedV1)).ShouldBe(
            ["CourseVersionId:Guid", "Type:ThumbnailTypeV1", "ReadUrl:Uri", "ExpiresAt:DateTimeOffset"],
            ignoreOrder: false);
    }

    [Fact]
    public void CourseVersionPublishedV3_survives_the_wire()
    {
        var contentRelease = new ContentReleaseV1(
            new string('a', 64),
            new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/0193/published/content-aaaa.json?sp=r&rsct=application%2Fjson&rscd=attachment&sig=fake"),
            new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1)));
        var published = new CourseVersionPublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            3,
            "Hygiene in der Apotheke",
            24,
            "Was die Apotheke täglich für saubere Hände tut.",
            contentRelease);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"content\":{\"sha256\":", Case.Sensitive);
        json.ShouldContain("rsct=application%2Fjson", Case.Sensitive);
    }

    /// <summary>#547: V3 is V2 without its chapters, which travel by claim check, and with the claim check last.</summary>
    [Fact]
    public void CourseVersionPublishedV3_is_V2_without_its_chapters_and_with_the_content_release_after_it()
    {
        Parameters(typeof(CourseVersionPublishedV3)).ShouldBe(
            ["CourseId:Guid", "CourseVersionId:Guid", "VersionNumber:Int32", "Title:String", "ValidityMonths:Int32", "Description:String", "Content:ContentReleaseV1"],
            ignoreOrder: false);
        Parameters(typeof(ContentReleaseV1)).ShouldBe(
            ["Sha256:String", "ReadUrl:Uri", "ExpiresAt:DateTimeOffset"],
            ignoreOrder: false);
        typeof(CourseVersionPublishedV3).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeTrue();
        typeof(CourseVersionPublishedV3).IsSealed.ShouldBeTrue();
    }

    /// <summary>
    /// #547: the event's body is bounded by its fields alone: no chapter, no chapter's text, no question or solution, at
    /// any depth; the content is only reachable through the claim check's URL.
    /// </summary>
    [Fact]
    public void CourseVersionPublishedV3_carries_no_chapter_text_or_question()
    {
        List<Type> types = [];
        List<string> parameters = [];
        Walk(typeof(CourseVersionPublishedV3), types, parameters);

        types.ShouldNotContain(typeof(CourseChapterV1));
        types.ShouldNotContain(typeof(CourseVersionContentV1));
        types.ShouldNotContain(typeof(ChapterKindV1));
        types.ShouldNotContain(typeof(TestQuestionV1));
        types.ShouldNotContain(typeof(AnswerOptionV1));
        types.ShouldNotContain(typeof(QuestionTypeV1));
        parameters.ShouldNotContain("Chapters");
        parameters.ShouldNotContain("Text");
        parameters.ShouldNotContain("Questions");
        parameters.ShouldNotContain("Options");
        parameters.ShouldNotContain("IsCorrect");
    }

    /// <summary>
    /// #547: the worst case V3 (a 150-character title and a 500-character description, both of characters the wire escapes
    /// as six bytes each, and a 2 KB read URL) stays far below Service Bus Standard's 256 KB: below 16 KiB.
    /// </summary>
    [Fact]
    public void The_worst_case_CourseVersionPublishedV3_serializes_below_16_KiB()
    {
        var prefix = $"https://probeaccount.blob.core.windows.net/editorial/course-versions/{Guid.CreateVersion7()}/published/content-{new string('f', 64)}.json?sp=r&rsct=application%2Fjson&rscd=attachment&sig=";
        var readUrl = new Uri(prefix + new string('A', 2048 - prefix.Length));
        var contentRelease = new ContentReleaseV1(new string('f', 64), readUrl, DateTimeOffset.MaxValue);
        var published = new CourseVersionPublishedV3(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            int.MaxValue,
            new string('ü', 150),
            int.MaxValue,
            new string('ß', 500),
            contentRelease);

        var json = Wire.ShouldSurviveTheWire(published);
        var bytes = Encoding.UTF8.GetByteCount(json);

        readUrl.AbsoluteUri.Length.ShouldBe(2048);
        bytes.ShouldBeGreaterThan(2048 + 650, "the worst case's title, description and URL are all on the wire");
        bytes.ShouldBeLessThan(16 * 1024);
    }

    /// <summary>#547: the content document round-trips through the one serializer Editorial and its consumers share.</summary>
    [Fact]
    public void ContentDocuments_round_trips_a_course_version_content()
    {
        var document = Content(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());

        var back = ContentDocuments.Deserialize<CourseVersionContentV1>(ContentDocuments.Serialize(document));

        back.CourseVersionId.ShouldBe(document.CourseVersionId);
        back.Chapters.ShouldBe(document.Chapters, ignoreOrder: false);
    }

    /// <summary>
    /// #547: serialization is deterministic, so a republish of the same version writes the same bytes, finds the same hash
    /// and so the same blob name; the hash is SHA-256 of those bytes, 64 lower-case hex characters.
    /// </summary>
    [Fact]
    public void ContentDocuments_gives_identical_bytes_and_hash_twice()
    {
        var version = Guid.CreateVersion7();
        var text = Guid.CreateVersion7();
        var pdf = Guid.CreateVersion7();
        var video = Guid.CreateVersion7();

        var first = ContentDocuments.Serialize(Content(version, text, pdf, video));
        var second = ContentDocuments.Serialize(Content(version, text, pdf, video));
        var hash = ContentDocuments.Sha256Of(first);

        second.ShouldBe(first);
        ContentDocuments.Sha256Of(second).ShouldBe(hash);
        hash.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(first)));
        Regex.IsMatch(hash, "^[0-9a-f]{64}$").ShouldBeTrue(hash);
    }

    /// <summary>#547: the document is written with the web defaults: camelCase names, the kind by name, no indentation.</summary>
    [Fact]
    public void ContentDocuments_writes_camel_case_the_kind_by_name_and_no_indentation()
    {
        var json = Encoding.UTF8.GetString(ContentDocuments.Serialize(Content(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7())));

        json.ShouldStartWith("{\"courseVersionId\":", Case.Sensitive);
        json.ShouldContain("\"chapters\":[{\"chapterId\":", Case.Sensitive);
        json.ShouldContain("\"kind\":\"Video\"", Case.Sensitive);
        json.ShouldNotContain("\n");
    }

    [Fact]
    public void TestDefinitionPublishedV2_survives_the_wire()
    {
        var contentRelease = new ContentReleaseV1(
            new string('c', 64),
            new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/0193/published/test-definition-cccc.json?sp=r&rsct=application%2Fjson&rscd=attachment&sig=fake"),
            new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1)));
        var published = new TestDefinitionPublishedV2(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            80,
            3,
            contentRelease);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"questions\":{\"sha256\":", Case.Sensitive);
        json.ShouldContain("/published/test-definition-", Case.Sensitive);
    }

    /// <summary>#547: test definition V2 is V1 without its questions, which travel by claim check, and with the claim check last.</summary>
    [Fact]
    public void TestDefinitionPublishedV2_is_V1_without_its_questions_and_with_the_content_release_after_it()
    {
        Parameters(typeof(TestDefinitionPublishedV2)).ShouldBe(
            ["CourseId:Guid", "CourseVersionId:Guid", "PassingScorePercent:Int32", "MaxAttempts:Int32", "Questions:ContentReleaseV1"],
            ignoreOrder: false);
        typeof(TestDefinitionPublishedV2).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeTrue();
        typeof(TestDefinitionPublishedV2).IsSealed.ShouldBeTrue();
    }

    /// <summary>
    /// #547: the solutions are only in the document, never in the event: no question, option or correctness at any depth,
    /// only the claim check's hash, URL and expiry.
    /// </summary>
    [Fact]
    public void TestDefinitionPublishedV2_carries_no_question_or_solution_outside_the_document()
    {
        List<Type> types = [];
        List<string> parameters = [];
        Walk(typeof(TestDefinitionPublishedV2), types, parameters);

        types.ShouldNotContain(typeof(TestQuestionV1));
        types.ShouldNotContain(typeof(AnswerOptionV1));
        types.ShouldNotContain(typeof(QuestionTypeV1));
        types.ShouldNotContain(typeof(TestDefinitionContentV1));
        parameters.ShouldNotContain("Text");
        parameters.ShouldNotContain("Options");
        parameters.ShouldNotContain("IsCorrect");
        Parameters(typeof(ContentReleaseV1)).ShouldBe(
            ["Sha256:String", "ReadUrl:Uri", "ExpiresAt:DateTimeOffset"],
            ignoreOrder: false);
    }

    /// <summary>#547: the document holds the version and its questions with their solutions, in test definition V1's shape.</summary>
    [Fact]
    public void TestDefinitionContentV1_holds_the_version_and_its_questions_in_v1s_shape()
    {
        Parameters(typeof(TestDefinitionContentV1)).ShouldBe(
            ["CourseVersionId:Guid", "Questions:IReadOnlyList`1"],
            ignoreOrder: false);
        typeof(TestDefinitionContentV1).GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First()
            .GetParameters()[1].ParameterType.ShouldBe(typeof(IReadOnlyList<TestQuestionV1>));
        typeof(TestDefinitionContentV1).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeFalse("a document, not an integration event");
    }

    /// <summary>
    /// #547: the worst case test definition V2 (a 2 KB read URL, the largest numbers) stays far below Service Bus
    /// Standard's 256 KB: below 16 KiB, however many questions the test has.
    /// </summary>
    [Fact]
    public void The_worst_case_TestDefinitionPublishedV2_serializes_below_16_KiB()
    {
        var prefix = $"https://probeaccount.blob.core.windows.net/editorial/course-versions/{Guid.CreateVersion7()}/published/test-definition-{new string('f', 64)}.json?sp=r&rsct=application%2Fjson&rscd=attachment&sig=";
        var readUrl = new Uri(prefix + new string('A', 2048 - prefix.Length));
        var contentRelease = new ContentReleaseV1(new string('f', 64), readUrl, DateTimeOffset.MaxValue);
        var published = new TestDefinitionPublishedV2(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            int.MaxValue,
            int.MaxValue,
            contentRelease);

        var json = Wire.ShouldSurviveTheWire(published);
        var bytes = Encoding.UTF8.GetByteCount(json);

        readUrl.AbsoluteUri.Length.ShouldBe(2048);
        bytes.ShouldBeGreaterThan(2048, "the worst case's URL is on the wire");
        bytes.ShouldBeLessThan(16 * 1024);
    }

    /// <summary>#547: the test definition document round-trips through the one serializer Editorial and Assessment share, solutions included.</summary>
    [Fact]
    public void ContentDocuments_round_trips_a_test_definition_content()
    {
        var document = TestDefinition(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());

        var back = ContentDocuments.Deserialize<TestDefinitionContentV1>(ContentDocuments.Serialize(document));

        back.CourseVersionId.ShouldBe(document.CourseVersionId);
        back.Questions.Count.ShouldBe(document.Questions.Count);
        foreach (var (question, original) in back.Questions.Zip(document.Questions))
        {
            question.QuestionId.ShouldBe(original.QuestionId);
            question.ChapterId.ShouldBe(original.ChapterId);
            question.Type.ShouldBe(original.Type);
            question.Text.ShouldBe(original.Text);
            question.Options.ShouldBe(original.Options, ignoreOrder: false);
        }
    }

    /// <summary>#547: the same test definition serializes to the same bytes and hash twice, so a republish finds the same blob name.</summary>
    [Fact]
    public void ContentDocuments_gives_identical_bytes_and_hash_twice_for_a_test_definition()
    {
        var version = Guid.CreateVersion7();
        var question = Guid.CreateVersion7();
        var chapter = Guid.CreateVersion7();
        var right = Guid.CreateVersion7();
        var wrong = Guid.CreateVersion7();

        var first = ContentDocuments.Serialize(TestDefinition(version, question, chapter, right, wrong));
        var second = ContentDocuments.Serialize(TestDefinition(version, question, chapter, right, wrong));
        var hash = ContentDocuments.Sha256Of(first);

        second.ShouldBe(first);
        ContentDocuments.Sha256Of(second).ShouldBe(hash);
        hash.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(first)));
        Regex.IsMatch(hash, "^[0-9a-f]{64}$").ShouldBeTrue(hash);
        Encoding.UTF8.GetString(first).ShouldContain("\"isCorrect\":true", Case.Sensitive);
    }

    /// <summary>A test definition with one single choice question in German, one option right and one wrong.</summary>
    private static TestDefinitionContentV1 TestDefinition(
        Guid version,
        Guid question,
        Guid chapter,
        Guid right,
        Guid wrong)
    {
        IReadOnlyList<AnswerOptionV1> options =
        [
            new AnswerOptionV1(right, "30 Sekunden", true),
            new AnswerOptionV1(wrong, "3 Sekunden", false),
        ];

        IReadOnlyList<TestQuestionV1> questions =
        [
            new TestQuestionV1(
                question,
                chapter,
                QuestionTypeV1.SingleChoice,
                "Wie lange wäscht man die Hände, „gründlich“?",
                options),
        ];
        return new(version, questions);
    }

    /// <summary>A version's content with a text, a PDF and a video chapter, the text in German.</summary>
    private static CourseVersionContentV1 Content(
        Guid version,
        Guid text,
        Guid pdf,
        Guid video)
    {
        IReadOnlyList<CourseChapterV1> chapters =
        [
            new CourseChapterV1(
                text,
                1,
                "Grundlagen",
                ChapterKindV1.Text,
                null,
                "# Grundlagen\n\nHände waschen, „gründlich“.",
                null),
            new CourseChapterV1(
                pdf,
                2,
                "Handout",
                ChapterKindV1.Pdf,
                null,
                null,
                "course-versions/hygiene/v3/handout.pdf"),
            new CourseChapterV1(
                video,
                3,
                "Praxis",
                ChapterKindV1.Video,
                754,
                null,
                "course-versions/hygiene/v3/praxis.mp4"),
        ];

        return new(version, chapters);
    }

    /// <summary>The primary constructor's parameters as "Name:Type", in order, nullability aside.</summary>
    private static List<string> Parameters(Type type)
    {
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        return [.. constructor.GetParameters().Select(parameter => $"{parameter.Name}:{(Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType).Name}")];
    }

    /// <summary>Every constructor parameter's type and name, through the element types of lists, at every depth.</summary>
    private static void Walk(
        Type type,
        List<Type> types,
        List<string> parameters)
    {
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        foreach (var parameter in constructor.GetParameters())
        {
            parameters.Add(parameter.Name ?? string.Empty);
            var parameterType = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
            var reached = parameterType.IsGenericType ? parameterType.GetGenericArguments()[0] : parameterType;
            types.Add(reached);
            if (reached.IsClass && reached != typeof(string) && reached.Namespace == typeof(CourseVersionPublishedV1).Namespace && !types.Take(types.Count - 1).Contains(reached))
            {
                Walk(reached, types, parameters);
            }
        }
    }

    /// <summary>#695: Editorial asks itself to index a course's content by the course's id alone.</summary>
    [Fact]
    public void CourseContentIndexRequestedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new CourseContentIndexRequestedV1(id));

        json.ShouldContain($"\"courseId\":\"{id}\"");
    }

    /// <summary>#695: Editorial announces its step of an erasure by the erasure's id alone.</summary>
    [Fact]
    public void EditorialErasureCompletedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new EditorialErasureCompletedV1(id));

        json.ShouldContain($"\"erasureId\":\"{id}\"");
    }
}
