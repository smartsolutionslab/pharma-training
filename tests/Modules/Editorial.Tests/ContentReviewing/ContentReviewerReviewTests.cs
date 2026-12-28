using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentReviewing.ContentReviewerAskTests;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentReviewing.ReviewAnswers;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentReviewing;

/// <summary>
/// The whole review as the handler runs it: the request from the version, the model's answer, and the checked hints. A
/// version that cannot be reviewed never reaches the model; a malformed answer gives no hints at all.
/// </summary>
public class ContentReviewerReviewTests
{
    [Theory]
    [InlineData("no chapters", "editorial.no-text-chapters-to-review")]
    [InlineData("only a pdf and a video", "editorial.no-text-chapters-to-review")]
    [InlineData("too much content", "editorial.too-much-content-to-review")]
    public async Task Review_refuses_before_asking_the_model_when_the_version_cannot_be_reviewed(
        string state,
        string code)
    {
        var version = Unreviewable(state);
        using var model = new FakeChatClient(Sound(1));

        var result = await ContentReviewer.ReviewAsync(model, version, TestContext.Current.CancellationToken);

        (result is ApiError).ShouldBeTrue();
        result.ShouldBeRefused().Code.ShouldBe(code);
        model.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Review_returns_the_hints_of_a_sound_answer()
    {
        var version = ContentReviewVersions.WithTextChapters("Händehygiene", "Flächen");
        var chapters = ContentReviewVersions.TextChapterIds(version);
        using var model = new FakeChatClient(Answer(
            Hint(2, "Gap", "Schritt 3 fehlt."),
            Hint(1, "Readability", "Der Satz ist zu lang.")));

        var result = await ContentReviewer.ReviewAsync(model, version, TestContext.Current.CancellationToken);

        (result is ContentReview).ShouldBeTrue();
        result.ShouldSucceed().Reviewed.ShouldBe(chapters);
        IReadOnlyList<ContentHint> expected =
        [
            new ContentHint(chapters[0], ContentHintKind.Readability, HintText.From("Der Satz ist zu lang.")),
            new ContentHint(chapters[1], ContentHintKind.Gap, HintText.From("Schritt 3 fehlt.")),
        ];
        result.ShouldSucceed().Hints.ShouldBe(expected);
        model.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Review_of_a_pdf_only_version_maps_hints_onto_its_pdf_chapters_and_names_the_scan_it_left_out()
    {
        var version = TestDrafting.TestDraftVersions.WithChapters(3, "PNP", out var ids);
        using var model = new FakeChatClient(Answer(Hint(2, "Contradiction", "„6 °C“ widerspricht „PDF-Kapitel 1“.")));

        var result = await ContentReviewer.ReviewAsync(model, version, TestContext.Current.CancellationToken);

        result.ShouldSucceed();
        result.ShouldSucceed().Reviewed.ShouldBe([ids[0], ids[2]]);
        IReadOnlyList<ContentHint> expected =
        [
            new ContentHint(
                ids[2],
                ContentHintKind.Contradiction,
                HintText.From("„6 °C“ widerspricht „PDF-Kapitel 1“.")),
        ];
        result.ShouldSucceed().Hints.ShouldBe(expected);
        result.ShouldSucceed().LeftOutChapters.ShouldBe([ids[1]]);
        result.ShouldSucceed().TruncatedChapters.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Alles gut.", nameof(ContentReviewDefect.Unreadable))]
    [InlineData("""{"hints":[{"chapter":3,"kind":"Gap","text":"Schritt 3 fehlt."}]}""", nameof(ContentReviewDefect.UnknownChapter))]
    [InlineData("""{"hints":[{"chapter":1,"kind":"Gap","text":"   "}]}""", nameof(ContentReviewDefect.InvalidHintText))]
    public async Task Review_reports_a_malformed_answer_and_returns_no_hints(
        string answer,
        string defect)
    {
        var version = ContentReviewVersions.WithTextChapters("Händehygiene", "Flächen");
        using var model = new FakeChatClient(answer);

        var result = await ContentReviewer.ReviewAsync(model, version, TestContext.Current.CancellationToken);

        Malformed(result, Enum.Parse<ContentReviewDefect>(defect));
    }

    private static CourseVersion Unreviewable(string state) => state switch
    {
        "no chapters" => Draft(),
        "only a pdf and a video" => FileChaptersOnly(),
        "too much content" => TooLong(),
        _ => throw new System.Diagnostics.UnreachableException(state),
    };

    private static CourseVersion FileChaptersOnly()
    {
        var version = Draft();
        (version.AddChapter(ContentReviewVersions.PdfChapter("Merkblatt")) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(ContentReviewVersions.VideoChapter("Lehrvideo")) is ChapterIdentifier).ShouldBeTrue();
        return version;
    }

    private static CourseVersion TooLong()
    {
        var version = Draft();
        (version.AddChapter(TextChapter(
            ChapterIdentifier.New(),
            "A",
            new string('a', MarkdownText.MaxLength))) is ChapterIdentifier).ShouldBeTrue();
        (version.AddChapter(TextChapter(
            ChapterIdentifier.New(),
            "B",
            new string('b', MarkdownText.MaxLength))) is ChapterIdentifier).ShouldBeTrue();
        return version;
    }
}
