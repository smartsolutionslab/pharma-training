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

        endpoints.MapGet("/erasures/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            (await dispatcher.QueryAsync(new GetErasure(id), cancellationToken)).ToHttpResult())
            .RequireAuthorization(OrganisationPolicyNames.ErasePersons);

        // #559: once an administrator has removed the account by hand, support records the step keycloak; 200 with the
        // erasure, 409 while the account still exists.
        endpoints.MapPost("/erasures/{id:guid}/steps/keycloak", RecordAccountDeletedAsync).RequireAuthorization(OrganisationPolicyNames.ErasePersons);
    }

    private static async Task<Results<Ok<OrganisationErasureDto>, ProblemHttpResult>> RecordAccountDeletedAsync(
        Guid id,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        // The empty Guid is no erasure's: ErasureId.From refuses it, which the host answers with 400 invalid-argument.
        var recorded = await dispatcher.SendAsync(new RecordErasureAccountDeleted(ErasureId.From(id)), cancellationToken);
        if (recorded.IsFailure)
        {
            return Result<OrganisationErasureDto, ApiError>.Failure(recorded.Error).ToHttpResult();
        }

        return (await dispatcher.QueryAsync(new GetErasure(id), cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Created<OrganisationErasureDto>, Ok<OrganisationErasureDto>, ProblemHttpResult>> RequestAsync(
        RequestOrganisationErasureRequest request,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var caller = CallerClaims.PersonOf(user);
        if (!caller.HasValue)
        {
            return Refused(PharmacyFailures.IdentityIncomplete());
        }

        // The empty Guid is no person's: PersonId.From refuses it, which the host answers with 400 invalid-argument.
        var command = new RequestErasure(PersonId.From(request.PersonId), caller.Value);
        var requested = await dispatcher.SendAsync(command, cancellationToken);
        if (requested.IsFailure)
        {
            return Refused(requested.Error);
        }

        return (await dispatcher.QueryAsync(new GetErasure(requested.Value.Id), cancellationToken))
            .ToCreatedOrOkHttpResult(requested.Value.Created, Location);
    }

    private static Results<Created<OrganisationErasureDto>, Ok<OrganisationErasureDto>, ProblemHttpResult> Refused(ApiError error) =>
        Result<OrganisationErasureDto, ApiError>.Failure(error).ToCreatedOrOkHttpResult(created: false, Location);

    private static string Location(OrganisationErasureDto erasure) => $"/organisation/erasures/{erasure.Id}";
}
