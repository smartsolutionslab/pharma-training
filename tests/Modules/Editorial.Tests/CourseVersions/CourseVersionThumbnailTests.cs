using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a draft takes a thumbnail and gives it up again; a version in any other state keeps what it has. The next
/// version starts with the thumbnail of the one it was drafted from, sharing its blob.
/// </summary>
public class CourseVersionThumbnailTests
{
    [Fact]
    public void A_draft_starts_without_a_thumbnail()
    {
        Draft().Thumbnail.ShouldBeNull();
    }

    [Fact]
    public void A_draft_takes_a_thumbnail_and_a_second_one_replaces_it()
    {
        var version = Draft();
        var first = ThumbnailOf(version, ".png");
        var second = ThumbnailOf(version, ".webp");

        (version.SetThumbnail(first) is Unit).ShouldBeTrue();
        (version.SetThumbnail(second) is Unit).ShouldBeTrue();

        version.Thumbnail.ShouldBe(second);
    }

    [Fact]
    public void A_draft_gives_its_thumbnail_up()
    {
        var version = Draft();
        (version.SetThumbnail(ThumbnailOf(version, ".png")) is Unit).ShouldBeTrue();

        var removed = version.RemoveThumbnail();

        (removed is Unit).ShouldBeTrue();
        version.Thumbnail.ShouldBeNull();
    }

    [Fact]
    public void Removing_a_thumbnail_a_draft_does_not_have_succeeds()
    {
        var version = Draft();

        (version.RemoveThumbnail() is Unit).ShouldBeTrue();

        version.Thumbnail.ShouldBeNull();
    }

    [Fact]
    public void Setting_or_removing_a_thumbnail_resets_no_approval()
    {
        var version = ReadyToSubmit();
        var changedBy = version.BlueprintChangedBy;

        (version.SetThumbnail(ThumbnailOf(version, ".jpg")) is Unit).ShouldBeTrue();
        (version.RemoveThumbnail() is Unit).ShouldBeTrue();

        version.Questions.ShouldAllBe(question => question.Review == ReviewState.Approved);
        version.BlueprintChangedBy.ShouldBe(
            changedBy,
            "a thumbnail is no test content: it records nobody for four eyes");
    }

    [Theory]
    [InlineData(CourseVersionStatus.InReview)]
    [InlineData(CourseVersionStatus.Published)]
    [InlineData(CourseVersionStatus.Superseded)]
    [InlineData(CourseVersionStatus.Retired)]
    public void A_version_that_is_no_draft_neither_takes_nor_gives_up_a_thumbnail(CourseVersionStatus status)
    {
        var version = InState(status, out var thumbnail);

        var set = version.SetThumbnail(ThumbnailOf(version, ".webp"));
        var removed = version.RemoveThumbnail();

        (set is DomainError).ShouldBeTrue($"a version {status} took a thumbnail");
        CourseVersionFailures.From(set.ShouldBeRefused()).Code.ShouldBe("editorial.not-a-draft");
        (removed is DomainError).ShouldBeTrue($"a version {status} gave its thumbnail up");
        CourseVersionFailures.From(removed.ShouldBeRefused()).Code.ShouldBe("editorial.not-a-draft");
        version.Thumbnail.ShouldBe(thumbnail);
    }

    [Fact]
    public void The_next_version_starts_with_the_thumbnail_of_the_one_it_was_drafted_from()
    {
        var published = InState(CourseVersionStatus.Published, out var thumbnail);

        var next = published.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();

        next.Thumbnail.ShouldBe(thumbnail, "the blob is shared, as copied chapters share their files (ADR 0002)");
        next.Description.ShouldBe(published.Description);
    }

    internal static BlobReference ThumbnailOf(
        CourseVersion version,
        string extension) =>
        BlobReference.From($"course-versions/{version.Id.Value:D}/thumbnails/{Guid.CreateVersion7():D}{extension}");

    /// <summary>
    /// A version with a description and a PNG thumbnail, both set while it was a draft, then brought to the state through
    /// the aggregate's own methods.
    /// </summary>
    private static CourseVersion InState(
        CourseVersionStatus status,
        out BlobReference thumbnail)
    {
        var version = ReadyToSubmit();
        (version.Describe(CourseDescription.From("Hygiene in der Apotheke: Hände, Flächen, Geräte.")) is Unit).ShouldBeTrue();
        thumbnail = ThumbnailOf(version, ".png");
        (version.SetThumbnail(thumbnail) is Unit).ShouldBeTrue();
        (version.SubmitForReview(Author) is Unit).ShouldBeTrue();
        if (status == CourseVersionStatus.InReview) return version;

        (version.Publish(Reviewer, ReviewPolicy.FourEyes, Now) is Unit).ShouldBeTrue();
        if (status == CourseVersionStatus.Superseded)
        {
            version.Supersede();
        }
        else if (status == CourseVersionStatus.Retired)
        {
            (version.Retire(Reviewer, Now) is Unit).ShouldBeTrue();
        }

        version.Status.ShouldBe(status);
        return version;
    }
}
