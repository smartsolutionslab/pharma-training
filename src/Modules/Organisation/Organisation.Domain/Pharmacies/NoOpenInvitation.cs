namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

public sealed record NoOpenInvitation(
    PharmacyIdentifier Pharmacy,
    MembershipIdentifier Membership)
    : DomainError("organisation.no-open-invitation", "This pharmacy has no such open invitation.");
