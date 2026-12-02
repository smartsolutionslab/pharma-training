using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published, once, with the chapter structure read through its claim check (#547,
/// docs/adr/0054). Not implemented yet: red first.
/// </summary>
public sealed class CourseVersionPublishedV3Consumer(ICourseVersionCopies versions, ILearningUnitOfWork unitOfWork, IClaimCheckReads claimChecks)
{
    private readonly ICourseVersionCopies versions = versions;
    private readonly ILearningUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    public Task HandleAsync(CourseVersionPublishedV3 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
