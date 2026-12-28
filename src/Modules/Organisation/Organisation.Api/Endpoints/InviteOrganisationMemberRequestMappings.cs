using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.InviteMember;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>The invitation the body asks for; what a refused address answers is the endpoint's to say.</summary>
internal static class InviteOrganisationMemberRequestMappings
{
    extension(InviteOrganisationMemberRequest request)
    {
        public bool TryToEmailAddress([NotNullWhen(true)] out EmailAddress? emailAddress) =>
            EmailAddress.TryFrom(request.Email, out emailAddress);

        public InviteMember ToInviteMember(
            PharmacyIdentifier pharmacy,
            OrganisationCaller caller,
            EmailAddress email) =>
            new(
                pharmacy,
                PersonIdentifier.From(caller.Person),
                email,
                request.JobFunction.ToDomain(),
                request.Role.ToDomain());
    }
}
