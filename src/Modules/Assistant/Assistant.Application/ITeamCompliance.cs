using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A pharmacy team's compliance, read from Compliance's matrix as the caller (#616 D10, D11).</summary>
public interface ITeamCompliance
{
    /// <summary>A page of the matrix's members, keeping only their overdue courses.</summary>
    Task<Result<AssistantTeamOverdueDto>> ListOverdueCoursesAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);
}
