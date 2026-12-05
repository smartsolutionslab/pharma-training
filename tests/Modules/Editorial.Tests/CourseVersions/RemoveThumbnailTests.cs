using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>#503: a draft gives its thumbnail up; one without a thumbnail answers the same, and a version that is no draft keeps its.</summary>
public class RemoveThumbnailTests
{
    private readonly InMemoryCourseVersionStore store = new();

    [Fact]
    public async Task A_drafts_thumbnail_is_removed_and_saved()
    {
        var version = Draft();
        version.SetThumbnail(CourseVersionThumbnailTests.ThumbnailOf(version, ".png")).IsSuccess.ShouldBeTrue();
        store.Stored.Add(version);

        var removed = await Handler().HandleAsync(
            new RemoveThumbnail(version.Id),
            TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.IsFailure ? removed.Error.Code : string.Empty);
        version.Thumbnail.ShouldBeNull();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Removing_a_thumbnail_a_draft_does_not_have_succeeds()
    {
        var version = Draft();
        store.Stored.Add(version);

        var first = await Handler().HandleAsync(new RemoveThumbnail(version.Id), TestContext.Current.CancellationToken);
        var second = await Handler().HandleAsync(
            new RemoveThumbnail(version.Id),
            TestContext.Current.CancellationToken);

        first.IsSuccess.ShouldBeTrue(first.IsFailure ? first.Error.Code : string.Empty);
        second.IsSuccess.ShouldBeTrue(second.IsFailure ? second.Error.Code : string.Empty);
        version.Thumbnail.ShouldBeNull();
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var removed = await Handler().HandleAsync(
            new RemoveThumbnail(CourseVersionId.New()),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            removed.IsFailure ? removed.Error : null,
            "editorial.course-version-not-found",
            HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_in_review_keeps_its_thumbnail()
    {
        var version = InReview();
        store.Stored.Add(version);

        var removed = await Handler().HandleAsync(
            new RemoveThumbnail(version.Id),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            removed.IsFailure ? removed.Error : null,
            "editorial.not-a-draft",
            HttpStatusCode.Conflict);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_removal_that_lost_the_race_is_told_the_version_changed()
    {
        var version = Draft();
        version.SetThumbnail(CourseVersionThumbnailTests.ThumbnailOf(version, ".png")).IsSuccess.ShouldBeTrue();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(Failure(LostRaces.VersionMovedOn()));

        var removed = await new RemoveThumbnailHandler(store, lostRace).HandleAsync(
            new RemoveThumbnail(version.Id),
            TestContext.Current.CancellationToken);

        AddFileChapterTests.ShouldBeRefused(
            removed.IsFailure ? removed.Error : null,
            "editorial.course-version-changed",
            HttpStatusCode.Conflict);
    }

    private RemoveThumbnailHandler Handler() => new(store, store);
}
