namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Every way <see cref="Pharmacy.RenewInvitation"/> refuses; a new one fails the build until it is mapped.</summary>
public union RenewInvitationError(
    NoOpenInvitation,
    InvitationRenewedTooSoon,
    TooManyInvitationsToday);
