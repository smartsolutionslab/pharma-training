namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;

/// <summary>Every way <see cref="InvitationRecipient.RequestMail"/> refuses; a new one fails the build until it is mapped.</summary>
public union RecipientMailError(RecipientMailedRecently);
