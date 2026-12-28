namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

public sealed record NoActiveMembership(
    PharmacyIdentifier Pharmacy,
    MembershipIdentifier Membership)
    : DomainError("organisation.no-active-membership", "This pharmacy has no such active membership.");
