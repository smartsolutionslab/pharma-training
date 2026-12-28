using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests;

/// <summary>
/// What Catalog's log tells an operator afterwards: a course version came into the catalogue, or was retired in it. Each
/// is one entry at Information, with ids only, written once its commit is done; a dropped duplicate writes none.
/// </summary>
public class CatalogBusinessEventsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryCourseVersionStore store = new();
    private readonly FakeClaimCheckReads claimChecks = new(new FakeTimeProvider(Now));
    private readonly FakeLogCollector log = new();
    private readonly Guid course = Guid.CreateVersion7();
    private readonly Guid courseVersion = Guid.CreateVersion7();

    [Fact]
    public async Task A_course_version_that_came_into_the_catalogue_is_logged_once()
    {
        var published = Published();

        await PublishAsync(published, store);
        await PublishAsync(published, store);

        ShouldTell("Version {CourseVersion} of course {Course} is in the catalogue.");
    }

    [Fact]
    public async Task A_retired_course_version_is_logged_once()
    {
        var retired = CourseVersionEvents.Retired(course, courseVersion);

        await RetireAsync(retired, store);
        await RetireAsync(retired, store);

        ShouldTell("Version {CourseVersion} of course {Course} is retired in the catalogue.");
    }

    [Fact]
    public async Task A_version_whose_content_has_to_be_asked_for_again_is_not_logged_as_in_the_catalogue()
    {
        await PublishAsync(Published(Now.AddMinutes(-1)), store);

        store.Published.ShouldHaveSingleItem();
        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task Nothing_is_logged_when_the_commit_fails()
    {
        var failing = new FailingCatalogUnitOfWork();

        await Should.ThrowAsync<InvalidOperationException>(() => PublishAsync(Published(), failing));
        await Should.ThrowAsync<InvalidOperationException>(() => RetireAsync(
            CourseVersionEvents.Retired(course, courseVersion),
            failing));

        log.GetSnapshot().ShouldBeEmpty();
    }

    /// <summary>Catalog learns of no person: the ids of the course and its version are all an entry holds.</summary>
    [Fact]
    public async Task No_entry_holds_anything_but_the_courses_and_the_versions_id()
    {
        await PublishAsync(Published(), store);
        await RetireAsync(CourseVersionEvents.Retired(course, courseVersion), store);

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(2);
        foreach (var entry in entries)
        {
            entry.StructuredState.ShouldNotBeNull()
                .Where(value => value.Key != "{OriginalFormat}")
                .Select(value => value.Value)
                .ShouldBe([course.ToString(), courseVersion.ToString()], ignoreOrder: true);
        }
    }

    private CourseVersionPublishedV3 Published(DateTimeOffset? expiresAt = null)
    {
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(
            courseVersion,
            CourseVersionEvents.ThreeChapters()));
        var content = CourseVersionEvents.Release(document, expiresAt ?? Now.AddMinutes(15));
        claimChecks.Serve(content.ReadUrl, document);
        return CourseVersionEvents.PublishedV3(course, courseVersion, 1, "Hygiene", content);
    }

    private Task PublishAsync(
        CourseVersionPublishedV3 published,
        ICatalogUnitOfWork unitOfWork) =>
        new CourseVersionPublishedV3Consumer(
            store,
            unitOfWork,
            claimChecks,
            new FakeLogger<CourseVersionPublishedV3Consumer>(log)).HandleAsync(
            published,
            TestContext.Current.CancellationToken);

    private Task RetireAsync(
        CourseVersionRetiredV1 retired,
        ICatalogUnitOfWork unitOfWork) =>
        new CourseVersionRetiredV1Consumer(
            store,
            unitOfWork,
            new FakeLogger<CourseVersionRetiredV1Consumer>(log)).HandleAsync(
            retired,
            TestContext.Current.CancellationToken);

    private void ShouldTell(string template)
    {
        var entry = log.GetSnapshot().ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        entry.GetStructuredStateValue("Course").ShouldBe(course.ToString());
        entry.GetStructuredStateValue("CourseVersion").ShouldBe(courseVersion.ToString());
    }
}
