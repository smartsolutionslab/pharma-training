namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

public sealed record InvitationNotFound(PharmacyIdentifier Pharmacy)
    : DomainError("organisation.invitation-not-found", "The invitation link is invalid or has already been used.");
