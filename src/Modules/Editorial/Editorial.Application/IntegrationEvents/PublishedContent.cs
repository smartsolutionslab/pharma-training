using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;

/// <summary>
/// Writes a published version's content document into Editorial's own container under its hash, and signs a read URL on
/// it, for the claim check <c>CourseVersionPublishedV3</c> carries (#547, docs/adr/0054). Stub: not implemented yet.
/// </summary>
public sealed class PublishedContent(IBlobWrites writes, IBlobUrls urls)
{
    public Task<ContentReleaseV1> ReleaseAsync(CourseVersion version, CancellationToken cancellationToken)
    {
        Ensure.That(writes).IsNotNull();
        Ensure.That(urls).IsNotNull();
        Ensure.That(version).IsNotNull();
        throw new NotImplementedException("#547 T3: release the version's content document.");
    }
}
