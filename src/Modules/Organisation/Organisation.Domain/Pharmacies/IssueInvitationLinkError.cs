namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Every way <see cref="Pharmacy.IssueInvitationLink"/> refuses; a new one fails the build until it is mapped.</summary>
public union IssueInvitationLinkError(
    NoOpenInvitation,
    InvitationExpired,
    InvitationLinkLimitReached);
