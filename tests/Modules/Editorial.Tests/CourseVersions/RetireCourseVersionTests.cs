using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RetireCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// An editor retires a published or superseded version, and the module announces it to Catalog and Compliance with
/// <see cref="CourseVersionRetiredV1"/>, sent only with a commit that succeeds.
/// </summary>
public class RetireCourseVersionTests
{
    private static readonly DateTimeOffset Start = new(2027, 6, 1, 8, 45, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(Start);

    [Fact]
    public async Task A_published_version_is_retired_and_announced()
    {
        var version = Published();
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (retired is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Retired);
        ShouldBeAnnounced(version);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_retirement_records_the_caller_and_the_time()
    {
        var version = Published();
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Approver),
            TestContext.Current.CancellationToken);

        (retired is Unit).ShouldBeTrue();
        version.RetiredBy.ShouldBe(Approver);
        version.RetiredAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    /// <summary>Retiring stays a one-person step: the editor who submitted the version retires it alone, with no review policy asked.</summary>
    [Fact]
    public async Task The_editor_who_submitted_the_version_retires_it_alone()
    {
        var version = Published();
        version.SubmittedBy.ShouldBe(Author);
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Author),
            TestContext.Current.CancellationToken);

        (retired is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Retired);
        version.RetiredBy.ShouldBe(Author);
    }

    [Fact]
    public async Task A_superseded_version_is_retired_too()
    {
        var version = Published();
        version.Supersede();
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (retired is Unit).ShouldBeTrue();
        version.Status.ShouldBe(CourseVersionStatus.Retired);
        ShouldBeAnnounced(version);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_draft_is_not_retired()
    {
        var version = DraftWithChapter(out _);
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        retired.ShouldBeRefused().Code.ShouldBe("editorial.not-published");
        retired.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        version.Status.ShouldBe(CourseVersionStatus.Draft);
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_version_that_does_not_exist_is_not_found()
    {
        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(CourseVersionIdentifier.New(), Reviewer),
            TestContext.Current.CancellationToken);

        retired.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        retired.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    /// <summary>
    /// The event goes to the unit of work, never around it, so the commit that lost the race takes it with it (ADR
    /// 0002: a lost race sends nothing): nothing reaches the committed events.
    /// </summary>
    [Fact]
    public async Task A_retire_that_lost_a_race_announces_nothing()
    {
        var version = Published();
        store.Stored.Add(version);
        var lostRace = Substitute.For<IEditorialUnitOfWork>();
        lostRace.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        var retired = await new RetireCourseVersionHandler(
            store,
            lostRace,
            time,
            NullLogger<RetireCourseVersionHandler>.Instance).HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        retired.ShouldBeRefused().ShouldBe(new CourseVersionChanged(version.Id));
        retired.ShouldBeRefused().Code.ShouldBe("editorial.course-version-changed");
        retired.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        await lostRace.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    /// <summary>#616: the retired version's content leaves what is published, so the course is indexed again, in the same save.</summary>
    [Fact]
    public async Task Retiring_requests_the_course_content_index_with_the_course_id_in_the_same_commit()
    {
        var version = Published();
        store.Stored.Add(version);

        var retired = await Handler().HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

        (retired is Unit).ShouldBeTrue();
        var commit = store.PublishedPerCommit.ShouldHaveSingleItem();
        commit.OfType<CourseContentIndexRequestedV1>().ShouldHaveSingleItem().CourseId.ShouldBe(version.Course.Value);
        commit.OfType<CourseVersionRetiredV1>().ShouldHaveSingleItem().CourseVersionId.ShouldBe(version.Id.Value);
    }

    private RetireCourseVersionHandler Handler() => new(
        store,
        store,
        time,
        NullLogger<RetireCourseVersionHandler>.Instance);

    private void ShouldBeAnnounced(CourseVersion version)
    {
        var announced = store.Published.Where(announced => announced is not CourseContentIndexRequestedV1).ShouldHaveSingleItem().ShouldBeOfType<CourseVersionRetiredV1>();
        announced.CourseId.ShouldBe(version.Course.Value);
        announced.CourseVersionId.ShouldBe(version.Id.Value);
    }
}
