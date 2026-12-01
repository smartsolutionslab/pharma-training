using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Editorial;

public class EditorialEventsTests
{
    [Fact]
    public void CourseVersionPublishedV1_survives_the_wire()
    {
        var published = new CourseVersionPublishedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            3,
            "Hygiene in der Apotheke",
            24,
            [
                new CourseChapterV1(Guid.CreateVersion7(), 1, "Grundlagen", ChapterKindV1.Text, null, "# Grundlagen\n\nHände waschen.", null),
                new CourseChapterV1(Guid.CreateVersion7(), 2, "Praxis", ChapterKindV1.Video, 754, null, "courses/hygiene/v3/praxis.mp4"),
            ]);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"kind\":\"Video\"", Case.Sensitive);
    }

    [Fact]
    public void TestDefinitionPublishedV1_survives_the_wire()
    {
        var published = new TestDefinitionPublishedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            80,
            3,
            [
                new TestQuestionV1(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    QuestionTypeV1.SingleChoice,
                    "Wie lange wäscht man die Hände?",
                    [
                        new AnswerOptionV1(Guid.CreateVersion7(), "30 Sekunden", true),
                        new AnswerOptionV1(Guid.CreateVersion7(), "3 Sekunden", false),
                    ]),
                new TestQuestionV1(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    QuestionTypeV1.MultipleChoice,
                    "Was gehört zur Händedesinfektion?",
                    [
                        new AnswerOptionV1(Guid.CreateVersion7(), "Fingerkuppen", true),
                        new AnswerOptionV1(Guid.CreateVersion7(), "Daumen", true),
                        new AnswerOptionV1(Guid.CreateVersion7(), "Ellenbogen", false),
                    ]),
            ]);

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
        var released = new ChapterFilesReleasedV1(
            Guid.CreateVersion7(),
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
            ]);

        var json = Wire.ShouldSurviveTheWire(released);

        json.ShouldContain("rsct=application%2Fpdf", Case.Sensitive);
    }

    [Fact]
    public void ReleasedChapterFileV1_carries_the_kind_by_name()
    {
        var released = new ChapterFilesReleasedV1(
            Guid.CreateVersion7(),
            [
                new ReleasedChapterFileV1(
                    Guid.CreateVersion7(),
                    ChapterKindV1.Video,
                    new Uri("https://probeaccount.blob.core.windows.net/editorial/course-versions/praxis.mp4?sp=r&sig=fake"),
                    new DateTimeOffset(2026, 11, 21, 9, 45, 0, TimeSpan.FromHours(1))),
            ]);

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
        Parameters(typeof(CourseVersionPublishedV2)).ShouldBe([.. Parameters(typeof(CourseVersionPublishedV1)), "Description:String"], ignoreOrder: false);
        typeof(CourseVersionPublishedV2).IsSubclassOf(typeof(IntegrationEvent)).ShouldBeTrue();
        typeof(CourseVersionPublishedV2).IsSealed.ShouldBeTrue();
    }

    [Fact]
    public void CourseVersionPublishedV2_survives_the_wire_with_its_description()
    {
        var published = new CourseVersionPublishedV2(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            3,
            "Hygiene in der Apotheke",
            24,
            [
                new CourseChapterV1(Guid.CreateVersion7(), 1, "Grundlagen", ChapterKindV1.Text, null, "# Grundlagen\n\nHände waschen.", null),
            ],
            "Was die Apotheke täglich für saubere Hände tut.\nZwei Absätze sind erlaubt.");

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"description\":\"Was die Apotheke", Case.Sensitive);
    }

    /// <summary>#503: a version published before descriptions existed is republished with none.</summary>
    [Fact]
    public void CourseVersionPublishedV2_carries_a_missing_description_as_null()
    {
        var published = new CourseVersionPublishedV2(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, "Hygiene", 24, [], null);

        var json = Wire.ShouldSurviveTheWire(published);

        json.ShouldContain("\"description\":null", Case.Sensitive);
        JsonSerializer.Deserialize<CourseVersionPublishedV2>(json, Wire.Options).ShouldNotBeNull().Description.ShouldBeNull();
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

    /// <summary>The primary constructor's parameters as "Name:Type", in order, nullability aside.</summary>
    private static List<string> Parameters(Type type)
    {
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        return [.. constructor.GetParameters().Select(parameter => $"{parameter.Name}:{(Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType).Name}")];
    }

    /// <summary>Every constructor parameter's type and name, through the element types of lists, at every depth.</summary>
    private static void Walk(Type type, List<Type> types, List<string> parameters)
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
}
