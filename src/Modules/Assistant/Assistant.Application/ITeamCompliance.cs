using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A pharmacy team's compliance, read from Compliance's matrix as the caller (#616 D10, D11).</summary>
public interface ITeamCompliance
{
    /// <summary>A page of the matrix's members, keeping only their overdue courses.</summary>
    Task<Result<AssistantTeamOverdueDto, ApiError>> ListOverdueCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);
}
