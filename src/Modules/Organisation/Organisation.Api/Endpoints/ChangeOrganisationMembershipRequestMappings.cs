using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.ChangeMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

internal static class ChangeOrganisationMembershipRequestMappings
{
    extension(ChangeOrganisationMembershipRequest request)
    {
        public ChangeMembership ToChangeMembership(
            PharmacyIdentifier pharmacy,
            MembershipIdentifier membership,
            OrganisationCaller caller) =>
            new(
                pharmacy,
                membership,
                PersonIdentifier.From(caller.Person),
                request.JobFunction.ToDomain(),
                request.Role.ToDomain());
    }
}
