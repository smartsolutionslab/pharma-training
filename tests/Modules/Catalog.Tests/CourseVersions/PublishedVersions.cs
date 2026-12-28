using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #547: stores a published version as Catalog takes it since V3, through <see cref="CourseVersionPublishedV3Consumer"/>
/// with its chapters served by claim check, for tests that only need a version in the store.
/// </summary>
internal static class PublishedVersions
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Publishes the version with <see cref="CourseVersionEvents.ThreeChapters"/>; answers the chapters it was published with.</summary>
    public static async Task<IReadOnlyList<CourseChapterV1>> PublishAsync(
        InMemoryCourseVersionStore store,
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        string title,
        string? description = null)
    {
        var chapters = CourseVersionEvents.ThreeChapters();
        var claimChecks = new FakeClaimCheckReads(new FakeTimeProvider(Now));
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, chapters));
        var content = CourseVersionEvents.Release(document, Now.AddMinutes(15));
        claimChecks.Serve(content.ReadUrl, document);
        await new CourseVersionPublishedV3Consumer(
            store,
            store,
            claimChecks,
            NullLogger<CourseVersionPublishedV3Consumer>.Instance).HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, courseVersionId, versionNumber, title, content, description),
            TestContext.Current.CancellationToken);
        return chapters;
    }
}
