using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.CancelAssignment;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetAssignment;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.GetComplianceMatrix;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListMyAssignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListPharmacyMembers;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>
/// The pharmacy routes without a body: what the route and the query name, already bound as Compliance's own values,
/// becomes the use case's request for the caller. A job function the endpoint let through is a defined one.
/// </summary>
public static class PharmacyRouteMappings
{
    extension(PharmacyIdentifier pharmacy)
    {
        public GetAssignment ToGetAssignment(
            AssignmentIdentifier assignment,
            ComplianceCaller caller) => new(pharmacy, assignment, caller.ToPersonIdentifier());

        public CancelAssignment ToCancelAssignment(
            AssignmentIdentifier assignment,
            ComplianceCaller caller) => new(pharmacy, assignment, caller.ToPersonIdentifier());

        public GetComplianceMatrix ToGetComplianceMatrix(
            ComplianceCaller caller,
            ComplianceJobFunction? jobFunction,
            Page page,
            PageSize pageSize) =>
            new(pharmacy, caller.ToPersonIdentifier(), jobFunction?.ToDomain(), page, pageSize);

        public ListPharmacyMembers ToListPharmacyMembers(
            ComplianceCaller caller,
            ComplianceJobFunction? jobFunction,
            Page page,
            PageSize pageSize) =>
            new(pharmacy, caller.ToPersonIdentifier(), jobFunction?.ToDomain(), page, pageSize);

        public ListMyAssignments ToListMyAssignments(
            ComplianceCaller caller,
            Page page,
            PageSize pageSize) => new(caller.ToPersonIdentifier(), pharmacy, page, pageSize);
    }
}
