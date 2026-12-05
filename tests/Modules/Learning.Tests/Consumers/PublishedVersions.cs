using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;

/// <summary>
/// #547: stores a published version as Learning takes it since V3, through <see cref="CourseVersionPublishedV3Consumer"/>
/// with its chapters served by claim check, for tests that only need a version copied.
/// </summary>
internal static class PublishedVersions
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    public static async Task PublishAsync(
        InMemoryCourseVersionCopies copies,
        Guid courseId,
        Guid courseVersionId,
        int versionNumber,
        IReadOnlyList<CourseChapterV1> chapters)
    {
        var claimChecks = new FakeClaimCheckReads(new FakeTimeProvider(Now));
        var document = ContentDocuments.Serialize(new CourseVersionContentV1(courseVersionId, chapters));
        var content = CourseVersionEvents.Release(document, Now.AddMinutes(15));
        claimChecks.Serve(content.ReadUrl, document);
        await new CourseVersionPublishedV3Consumer(copies, copies, claimChecks).HandleAsync(
            CourseVersionEvents.PublishedV3(courseId, courseVersionId, versionNumber, content),
            TestContext.Current.CancellationToken);
    }
}
