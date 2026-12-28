using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>
/// A manager reads one assignment of their pharmacy with its history, changes its due date or withdraws it (#30). Open
/// to every signed-in person: whether the caller may do so in that pharmacy is decided by the handler from Compliance's
/// copy of their membership (docs/adr/0003). A change or withdrawal returns nothing, so it answers 200 with
/// <see cref="Unit"/>. An id that cannot be one, the empty Guid among them, does not bind: the host answers it with 400
/// <c>invalid-argument</c> before any use case runs.
/// </summary>
public sealed class AssignmentChangeEndpoints : IEndpoint
{
    private const string Route = "/pharmacies/{id:guid}/assignments/{assignmentId:guid}";

    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(Route, GetAsync).RequireAuthorization();
        endpoints.MapPatch(Route, ChangeAsync).RequireAuthorization();
        endpoints.MapDelete(Route, WithdrawAsync).RequireAuthorization();
    }

    private static async Task<Results<Ok<ComplianceAssignmentDto>, ProblemHttpResult>> GetAsync(
        PharmacyIdentifier id,
        AssignmentIdentifier assignmentId,
        ComplianceCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        (await dispatcher.QueryAsync(id.ToGetAssignment(assignmentId, caller), cancellationToken)).ToHttpResult();

    private static async Task<Results<Ok<Unit>, ProblemHttpResult>> ChangeAsync(
        PharmacyIdentifier id,
        AssignmentIdentifier assignmentId,
        ChangeComplianceAssignmentRequest request,
        ComplianceCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        // A body without a due date is not read as 0001-01-01 and then told the date is past.
        if (request.DueDate is null) return AssignmentFailures.DueDateMissing().ToProblem();

        // What the caller got wrong is refused before it becomes a value object, whose factory would throw on it.
        ChangeReason? reason = null;
        if (!string.IsNullOrWhiteSpace(request.Reason))
        {
            if (!request.TryToChangeReason(out var given)) return AssignmentFailures.InvalidChangeReason().ToProblem();

            reason = given;
        }

        var command = request.ToChangeAssignmentDueDate(id, assignmentId, reason, caller);
        return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Ok<Unit>, ProblemHttpResult>> WithdrawAsync(
        PharmacyIdentifier id,
        AssignmentIdentifier assignmentId,
        ComplianceCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(id.ToCancelAssignment(assignmentId, caller), cancellationToken)).ToHttpResult();
}
