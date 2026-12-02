using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published, once, with the chapters read through its claim check (#547,
/// docs/adr/0054). Not implemented yet: red first.
/// </summary>
public sealed class CourseVersionPublishedV3Consumer(ICourseVersionStore versions, ICatalogUnitOfWork unitOfWork, IClaimCheckReads claimChecks)
{
    private readonly ICourseVersionStore versions = versions;
    private readonly ICatalogUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    public Task HandleAsync(CourseVersionPublishedV3 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
