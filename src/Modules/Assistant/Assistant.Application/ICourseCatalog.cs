using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The catalog's courses, read from Catalog as the caller (#616 D19): each course's id and title only.</summary>
public interface ICourseCatalog
{
    /// <summary>A page of the catalog's courses, as Catalog pages them.</summary>
    Task<Result<PagedResult<AssistantCourseDto>, ApiError>> ListCoursesAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);
}
