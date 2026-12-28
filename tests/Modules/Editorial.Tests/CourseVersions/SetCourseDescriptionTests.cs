using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetCourseDescription;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>#503: an editor sets a draft's description; it is saved through the version's row version like any content.</summary>
public class SetCourseDescriptionTests
{
    private static readonly CourseDescription Teaser = CourseDescription.From("Was die Apotheke täglich für saubere Hände tut.");

    [Fact]
    public void Setting_a_description_is_a_command()
    {
        typeof(ICommand<Result<Unit>>).IsAssignableFrom(typeof(SetCourseDescription)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_drafts_description_is_set_once_committed()
    {
        var store = new InMemoryCourseVersionStore();
        var version = Draft();
        store.Stored.Add(version);

        var set = await Handler(store).HandleAsync(
            new SetCourseDescription(version.Id, Teaser),
            TestContext.Current.CancellationToken);

        (set is Unit).ShouldBeTrue();
        version.Description.ShouldBe(Teaser);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var store = new InMemoryCourseVersionStore();

        var set = await Handler(store).HandleAsync(
            new SetCourseDescription(CourseVersionIdentifier.New(), Teaser),
            TestContext.Current.CancellationToken);

        set.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        set.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_in_review_keeps_its_description()
    {
        var store = new InMemoryCourseVersionStore();
        var version = InReview();
        var before = version.Description;
        store.Stored.Add(version);

        var set = await Handler(store).HandleAsync(
            new SetCourseDescription(version.Id, CourseDescription.From("Etwas anderes.")),
            TestContext.Current.CancellationToken);

        set.ShouldBeRefused().Code.ShouldBe("editorial.not-a-draft");
        set.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        version.Description.ShouldBe(before);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_description_that_lost_the_race_is_told_the_version_changed()
    {
        var store = new InMemoryCourseVersionStore();
        var version = Draft();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var set = await new SetCourseDescriptionHandler(store, lostRace).HandleAsync(
            new SetCourseDescription(version.Id, Teaser),
            TestContext.Current.CancellationToken);

        set.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id.Value));
        set.ShouldBeRefused().Code.ShouldBe("editorial.course-version-changed");
        set.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public void An_invalid_description_is_a_bad_request_with_its_own_code_and_message()
    {
        var error = new InvalidDescription();

        error.Code.ShouldBe("editorial.invalid-description");
        error.Message.ShouldBe("A description is 1 to 500 characters of plain text.");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static SetCourseDescriptionHandler Handler(InMemoryCourseVersionStore store) => new(store, store);
}
