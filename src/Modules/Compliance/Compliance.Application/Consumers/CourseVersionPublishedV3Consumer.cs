using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Stores a course version Editorial published (#547: from V3, whose content travels by claim check and is never read
/// here), once, with the course's description.
/// </summary>
public sealed class CourseVersionPublishedV3Consumer
{
    private readonly ICourseVersionStore versions;

    private readonly IComplianceUnitOfWork unitOfWork;

    public CourseVersionPublishedV3Consumer(ICourseVersionStore versions, IComplianceUnitOfWork unitOfWork)
    {
        this.versions = versions;
        this.unitOfWork = unitOfWork;
    }

    public Task HandleAsync(CourseVersionPublishedV3 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
