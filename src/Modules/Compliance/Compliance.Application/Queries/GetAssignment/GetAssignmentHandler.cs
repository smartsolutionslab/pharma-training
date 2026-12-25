using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetAssignment;

/// <summary>
/// Reads an assignment of the pharmacy with its history (who changed what when), whatever its status, once the caller
/// may assign courses there (docs/adr/0003). One of another pharmacy is not found through this one.
/// </summary>
public sealed class GetAssignmentHandler(
    IMemberStore members,
    IAssignmentStore assignments)
    : IQueryHandler<GetAssignment, Result<ComplianceAssignmentDto>>
{
    public async Task<Result<ComplianceAssignmentDto>> HandleAsync(
        GetAssignment query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var access = await ComplianceAccess.RequireAsync(
            members,
            query.By,
            query.Pharmacy,
            Capability.AssignCourses,
            cancellationToken);
        return access switch
        {
            ApiError error => error,
            CurrentMembership => await ReadAsync(query, cancellationToken),
        };
    }

    private async Task<Result<ComplianceAssignmentDto>> ReadAsync(
        GetAssignment query,
        CancellationToken cancellationToken)
    {
        var found = await assignments.ReadInPharmacyAsync(query.Pharmacy, query.Assignment, cancellationToken);
        if (found is not { } assignment) return AssignmentFailures.AssignmentNotFound(query.Assignment.Value);

        return assignment.ToDto();
    }
}
