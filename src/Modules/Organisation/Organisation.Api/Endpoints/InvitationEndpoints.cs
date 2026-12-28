using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;
using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.InviteMember;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RenewInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RevokeInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyInvitations;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>
/// List a pharmacy's invitations, open or run out, invite an address, renew an invitation with a fresh link, or revoke
/// it, and accept one with the link's token. Any signed-in user may ask; whether they may is decided by their own
/// membership in the pharmacy (managing members), or, to accept, by the token and the account's verified address, not
/// by a realm role. Invite and renew each request an invitation mail, which is limited (docs/adr/0004): renewing
/// within 10 minutes of the invitation's latest mail, or mailing beyond the pharmacy's 50 a UTC day, answers 429 with
/// <c>Retry-After</c> and the instant as <c>retryAt</c>; so does mailing an address within 10 minutes of its latest
/// invitation mail from any pharmacy (<c>organisation.recipient-mailed-recently</c>), or a signed-in user's mailing
/// beyond their 100 a UTC day across every pharmacy (<c>organisation.too-many-invitations-sent-today</c>). Accepting is limited per user, 10 a minute and 100 a day by
/// default: over it, 429 <c>organisation.accept-limit-reached</c> with <c>Retry-After</c>, and the accept is not tried.
/// </summary>
public sealed class InvitationEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/pharmacies/{id}/invitations",
            async (PharmacyIdentifier id, Page? page, PageSize? pageSize, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var query = caller.ToListPharmacyInvitations(id, page ?? Page.First, pageSize ?? PageSize.Default);
                return (await dispatcher.QueryAsync(query, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapPost(
            "/pharmacies/{id}/invitations",
            async (PharmacyIdentifier id, InviteOrganisationMemberRequest request, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // The invitation has no resource of its own: its location is the pharmacy that holds it.
                string Location(Guid membership) => $"/organisation/pharmacies/{id}";

                if (!request.TryToEmailAddress(out var email)) return PharmacyFailures.InvalidEmail().ToProblem();

                // The enums' converters also read numbers, so an undefined one is the caller's mistake, never a mapping's bug.
                if (!Enum.IsDefined(request.JobFunction)) return PharmacyFailures.InvalidJobFunction().ToProblem();

                if (!Enum.IsDefined(request.Role)) return PharmacyFailures.InvalidMembershipRole().ToProblem();

                var command = request.ToInviteMember(id, caller, email);
                var invited = await dispatcher.SendAsync(command, cancellationToken);
                return invited.ToCreatedHttpResult(membership => membership.Value, Location);
            }).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        endpoints.MapPost(
            "/pharmacies/{id}/invitations/{membershipId}/renew",
            async (PharmacyIdentifier id, MembershipIdentifier membershipId, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var command = caller.ToRenewInvitation(id, membershipId);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        endpoints.MapDelete(
            "/pharmacies/{id}/invitations/{membershipId}",
            async (PharmacyIdentifier id, MembershipIdentifier membershipId, OrganisationCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                var command = caller.ToRevokeInvitation(id, membershipId);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization();

        endpoints.MapPost(
            "/invitations/accept",
            async (AcceptOrganisationInvitationRequest request, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // Who accepts comes from the token alone, never from the body.
                if (CallerClaims.Of(user) is not { } caller) return PharmacyFailures.IdentityIncomplete().ToProblem();

                if (!request.TryToInvitationToken(out var token))
                {
                    return PharmacyFailures.InvalidInvitationToken().ToProblem();
                }

                var command = caller.ToAcceptInvitation(token, CallerClaims.HasVerifiedEmail(user));
                var accepted = await dispatcher.SendAsync(command, cancellationToken);
                return accepted.ToHttpResult(pharmacy => pharmacy.Value);
            }).RequireAuthorization()
            .RequireUserRateLimit(OrganisationLimits.AcceptInvitation);
    }
}
