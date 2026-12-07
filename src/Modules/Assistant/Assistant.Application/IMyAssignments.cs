using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The caller's own assignments in a pharmacy, read from Compliance as the caller (#616 D10, D11).</summary>
public interface IMyAssignments
{
    /// <summary>A page of the caller's open courses in the pharmacy, as Compliance pages them.</summary>
    Task<Result<PagedResult<AssistantOpenCourseDto>, ApiError>> ListOpenCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);
}
