using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.EndMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RenewInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RevokeInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetMyPharmacy;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListMyPharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyInvitations;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyMembers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>The caller and what the route names, as the commands and queries the endpoints without a body send.</summary>
internal static class OrganisationCallerMappings
{
    extension(OrganisationCaller caller)
    {
        public GetMyPharmacy ToGetMyPharmacy(PharmacyIdentifier pharmacy) =>
            new(pharmacy, PersonIdentifier.From(caller.Person));

        public ListMyPharmacies ToListMyPharmacies(
            Page page,
            PageSize pageSize) =>
            new(PersonIdentifier.From(caller.Person), page, pageSize);

        public ListPharmacyMembers ToListPharmacyMembers(
            PharmacyIdentifier pharmacy,
            Page page,
            PageSize pageSize) =>
            new(pharmacy, PersonIdentifier.From(caller.Person), page, pageSize);

        public ListPharmacyInvitations ToListPharmacyInvitations(
            PharmacyIdentifier pharmacy,
            Page page,
            PageSize pageSize) =>
            new(pharmacy, PersonIdentifier.From(caller.Person), page, pageSize);

        public EndMembership ToEndMembership(
            PharmacyIdentifier pharmacy,
            MembershipIdentifier membership) =>
            new(pharmacy, membership, PersonIdentifier.From(caller.Person));

        public RenewInvitation ToRenewInvitation(
            PharmacyIdentifier pharmacy,
            MembershipIdentifier membership) =>
            new(pharmacy, membership, PersonIdentifier.From(caller.Person));

        public RevokeInvitation ToRevokeInvitation(
            PharmacyIdentifier pharmacy,
            MembershipIdentifier membership) =>
            new(pharmacy, membership, PersonIdentifier.From(caller.Person));
    }
}
