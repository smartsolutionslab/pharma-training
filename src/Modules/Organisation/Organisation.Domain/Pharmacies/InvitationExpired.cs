namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

public sealed record InvitationExpired(
    PharmacyIdentifier Pharmacy,
    MembershipIdentifier Membership)
    : DomainError("organisation.invitation-expired", "The invitation has expired; ask for a new one.");
