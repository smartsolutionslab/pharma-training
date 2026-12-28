using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RequestErasure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetErasure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>
/// Request a person's erasure (GDPR Art. 17, #115) and read it back from the erasure log. Support staff only, through
/// the policy <see cref="OrganisationPolicyNames.ErasePersons"/>; the requester is the caller.
/// </summary>
public sealed class ErasureEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        // 201 with the erasure's location when this call logged it, 200 with the person's erasure still pending (#514).
        endpoints.MapPost("/erasures", RequestAsync).RequireAuthorization(OrganisationPolicyNames.ErasePersons);

        endpoints.MapGet(
            "/erasures/{id}",
            async (ErasureIdentifier id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.QueryAsync(new GetErasure(id), cancellationToken)).ToHttpResult())
            .RequireAuthorization(OrganisationPolicyNames.ErasePersons);

        // #559: once an administrator has removed the account by hand, support records the step keycloak; 200 with the
        // erasure, 409 while the account still exists.
        endpoints.MapPost(
            "/erasures/{id}/steps/keycloak",
            RecordAccountDeletedAsync).RequireAuthorization(OrganisationPolicyNames.ErasePersons);
    }

    private static async Task<Results<Ok<OrganisationErasureDto>, ProblemHttpResult>> RecordAccountDeletedAsync(
        ErasureIdentifier id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var recorded = await dispatcher.SendAsync(new RecordErasureAccountDeleted(id), cancellationToken);
        if (recorded is ApiError error) return error.ToProblem();

        return (await dispatcher.QueryAsync(new GetErasure(id), cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Created<OrganisationErasureDto>, Ok<OrganisationErasureDto>, ProblemHttpResult>> RequestAsync(
        RequestOrganisationErasureRequest request,
        OrganisationCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var command = request.ToRequestErasure(caller);
        return await dispatcher.SendAsync(command, cancellationToken) switch
        {
            ApiError error => error.ToProblem(),
            RequestedErasure requested => (await dispatcher.QueryAsync(new GetErasure(requested.Id), cancellationToken))
                .ToCreatedOrOkHttpResult(requested.Outcome == ErasureRequestOutcome.Logged, Location),
        };
    }

    private static string Location(OrganisationErasureDto erasure) => $"/organisation/erasures/{erasure.Id}";
}
