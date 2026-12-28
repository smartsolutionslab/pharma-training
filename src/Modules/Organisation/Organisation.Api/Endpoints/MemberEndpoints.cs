using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.ChangeMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.EndMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyMembers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>
/// List a pharmacy's active members, end a membership, or change its job function and role. Any signed-in user may
/// ask; whether they may is decided by their own membership in the pharmacy (its management only), not by a realm role.
/// </summary>
public sealed class MemberEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/pharmacies/{id:guid}/members",
            async (Guid id, Page? page, PageSize? pageSize, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (CallerClaims.PersonOf(user) is not { } person)
                {
                    return PharmacyFailures.IdentityIncomplete().ToProblem();
                }

                // An empty id names nothing: answered as not found, as the other pharmacy endpoints do, before its factory would refuse it.
                if (id == Guid.Empty) return PharmacyFailures.NotFound(id).ToProblem();

                var query = new ListPharmacyMembers(
                    id.ToPharmacyId(),
                    person,
                    page ?? Page.First,
                    pageSize ?? PageSize.Default);
                return (await dispatcher.QueryAsync(query, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapDelete(
            "/pharmacies/{id:guid}/members/{membershipId:guid}",
            async (Guid id, Guid membershipId, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (CallerClaims.PersonOf(user) is not { } person)
                {
                    return PharmacyFailures.IdentityIncomplete().ToProblem();
                }

                if (Unknown(id, membershipId) is { } unknown) return unknown.ToProblem();

                var command = new EndMembership(id.ToPharmacyId(), membershipId.ToMembershipId(), person);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapPatch(
            "/pharmacies/{id:guid}/members/{membershipId:guid}",
            async (Guid id, Guid membershipId, ChangeOrganisationMembershipRequest request, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (CallerClaims.PersonOf(user) is not { } person)
                {
                    return PharmacyFailures.IdentityIncomplete().ToProblem();
                }

                // The enums' converters also read numbers, so an undefined one is the caller's mistake, never a mapping's bug.
                if (!Enum.IsDefined(request.JobFunction)) return PharmacyFailures.InvalidJobFunction().ToProblem();

                if (!Enum.IsDefined(request.Role)) return PharmacyFailures.InvalidMembershipRole().ToProblem();

                if (Unknown(id, membershipId) is { } unknown) return unknown.ToProblem();

                var command = new ChangeMembership(
                    id.ToPharmacyId(),
                    membershipId.ToMembershipId(),
                    person,
                    request.JobFunction.ToDomain(),
                    request.Role.ToDomain());
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();
    }

    /// <summary>An empty id names nothing: answered as not found, as the other pharmacy endpoints do, before its factory would refuse it.</summary>
    private static ApiError? Unknown(
        Guid pharmacy,
        Guid membership)
    {
        if (pharmacy == Guid.Empty) return PharmacyFailures.NotFound(pharmacy);

        if (membership == Guid.Empty) return PharmacyFailures.MembershipNotFound(membership);

        return null;
    }
}
