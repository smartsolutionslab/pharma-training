using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RetireCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReturnToDraft;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SubmitForReview;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests;

/// <summary>
/// What Editorial's log tells an operator afterwards: a course version submitted for review, returned, published or
/// retired. Each is one entry at Information with the version's and the course's ids, never an editor's id or the
/// reason of a return, written once its commit is done; a refusal and a lost race write none.
/// </summary>
public class EditorialBusinessEventsTests
{
    private const string Reason = "Kapitel 2 braucht eine Quelle.";

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2027, 5, 3, 11, 20, 0, TimeSpan.Zero));
    private readonly FakeLogCollector log = new();

    [Fact]
    public async Task A_version_submitted_for_review_is_logged_once()
    {
        var version = Stored(Submittable());

        (await SubmitAsync(version, store)).ShouldSucceed();
        (await SubmitAsync(version, store)).ShouldBeRefused();

        ShouldTell("Version {CourseVersion} of course {Course} is submitted for review.", version);
    }

    [Fact]
    public async Task A_version_returned_to_draft_is_logged_once()
    {
        var version = Stored(InReview());

        (await ReturnAsync(version, store)).ShouldSucceed();
        (await ReturnAsync(version, store)).ShouldBeRefused();

        ShouldTell("Version {CourseVersion} of course {Course} is returned to draft.", version);
    }

    [Fact]
    public async Task A_published_version_is_logged_once()
    {
        var version = Stored(InReview());

        (await PublishAsync(version, store)).ShouldSucceed();
        (await PublishAsync(version, store)).ShouldBeRefused();

        ShouldTell("Version {CourseVersion} of course {Course} is published.", version);
    }

    [Fact]
    public async Task A_retired_version_is_logged_once()
    {
        var version = Stored(Published());

        (await RetireAsync(version, store)).ShouldSucceed();
        (await RetireAsync(version, store)).ShouldBeRefused();

        ShouldTell("Version {CourseVersion} of course {Course} is retired.", version);
    }

    [Fact]
    public async Task A_change_that_lost_the_race_is_not_logged()
    {
        var losing = Substitute.For<IEditorialUnitOfWork>();
        losing.TryCommitAsync(Arg.Any<CancellationToken>()).Returns(LostRaces.VersionMovedOn());

        ShouldHaveLost(await SubmitAsync(Stored(Submittable()), losing));
        ShouldHaveLost(await ReturnAsync(Stored(InReview()), losing));
        ShouldHaveLost(await PublishAsync(Stored(InReview()), losing));
        ShouldHaveLost(await RetireAsync(Stored(Published()), losing));

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_an_editors_id_or_the_reason_of_a_return()
    {
        var version = Stored(Submittable());
        (await SubmitAsync(version, store)).ShouldSucceed();
        (await ReturnAsync(version, store)).ShouldSucceed();
        (await SubmitAsync(version, store)).ShouldSucceed();
        (await PublishAsync(version, store)).ShouldSucceed();
        (await RetireAsync(version, store)).ShouldSucceed();

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(5);
        string[] kept = [Author.Value.ToString(), Reviewer.Value.ToString(), Reason];
        foreach (var entry in entries)
        {
            kept.ShouldAllBe(value => !entry.Message.Contains(value, StringComparison.OrdinalIgnoreCase));
            entry.StructuredState.ShouldNotBeNull().ShouldAllBe(value => !kept.Contains(value.Value));
        }
    }

    private static CourseVersion Submittable()
    {
        var version = ReadyToSubmit();
        version.Describe(DefaultDescription).ShouldSucceed();
        return version;
    }

    private static void ShouldHaveLost(Result<Unit> result) =>
        result.ShouldBeRefused().Code.ShouldBe("editorial.course-version-changed");

    private CourseVersion Stored(CourseVersion version)
    {
        store.Stored.Add(version);
        return version;
    }

    private Task<Result<Unit>> SubmitAsync(
        CourseVersion version,
        IEditorialUnitOfWork unitOfWork) =>
        new SubmitForReviewHandler(store, unitOfWork, new FakeLogger<SubmitForReviewHandler>(log)).HandleAsync(
            new SubmitForReview(version.Id, Author),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> ReturnAsync(
        CourseVersion version,
        IEditorialUnitOfWork unitOfWork)
    {
        var returnToDraft = new ReturnToDraft(version.Id, Reviewer, ReviewersName, ReturnReason.From(Reason));
        return new ReturnToDraftHandler(
            store,
            store,
            unitOfWork,
            time,
            new FakeLogger<ReturnToDraftHandler>(log)).HandleAsync(
            returnToDraft,
            TestContext.Current.CancellationToken);
    }

    private Task<Result<Unit>> PublishAsync(
        CourseVersion version,
        IEditorialUnitOfWork unitOfWork) =>
        new PublishCourseVersionHandler(
            store,
            unitOfWork,
            new FakeBlobUrls(time),
            new InMemoryBlobWrites(),
            ReviewSettings.Default,
            time,
            new FakeLogger<PublishCourseVersionHandler>(log)).HandleAsync(
            new PublishCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> RetireAsync(
        CourseVersion version,
        IEditorialUnitOfWork unitOfWork) =>
        new RetireCourseVersionHandler(
            store,
            unitOfWork,
            time,
            new FakeLogger<RetireCourseVersionHandler>(log)).HandleAsync(
            new RetireCourseVersion(version.Id, Reviewer),
            TestContext.Current.CancellationToken);

    private void ShouldTell(
        string template,
        CourseVersion version)
    {
        var entry = log.GetSnapshot().ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        entry.GetStructuredStateValue("CourseVersion").ShouldBe(version.Id.Value.ToString());
        entry.GetStructuredStateValue("Course").ShouldBe(version.Course.Value.ToString());
    }
}
