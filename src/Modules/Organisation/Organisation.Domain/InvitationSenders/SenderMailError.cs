namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;

/// <summary>Every way <see cref="InvitationSender.RequestMail"/> refuses; a new one fails the build until it is mapped.</summary>
public union SenderMailError(TooManyInvitationsSentToday);
