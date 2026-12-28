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
            "/pharmacies/{id}/members",
            async (PharmacyIdentifier id, Page? page, PageSize? pageSize, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var query = caller.ToListPharmacyMembers(id, page ?? Page.First, pageSize ?? PageSize.Default);
                return (await dispatcher.QueryAsync(query, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapDelete(
            "/pharmacies/{id}/members/{membershipId}",
            async (PharmacyIdentifier id, MembershipIdentifier membershipId, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var command = caller.ToEndMembership(id, membershipId);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapPatch(
            "/pharmacies/{id}/members/{membershipId}",
            async (PharmacyIdentifier id, MembershipIdentifier membershipId, ChangeOrganisationMembershipRequest request, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // The enums' converters also read numbers, so an undefined one is the caller's mistake, never a mapping's bug.
                if (!Enum.IsDefined(request.JobFunction)) return PharmacyFailures.InvalidJobFunction().ToProblem();

                if (!Enum.IsDefined(request.Role)) return PharmacyFailures.InvalidMembershipRole().ToProblem();

                var command = request.ToChangeMembership(id, membershipId, caller);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();
    }
}
