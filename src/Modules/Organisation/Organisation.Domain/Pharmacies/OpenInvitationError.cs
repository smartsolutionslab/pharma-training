namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Every way <see cref="Pharmacy.WithdrawInvitationLink"/>, <see cref="Pharmacy.RecordInvitationMailed"/> and <see cref="Pharmacy.RevokeInvitation"/> refuse; a new one fails the build until it is mapped.</summary>
public union OpenInvitationError(NoOpenInvitation);
