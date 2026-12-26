using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

internal static class InvitationLimitsSettingsMappings
{
    extension(InvitationLimitsSettings settings)
    {
        public InvitationMailLimits ToInvitationMailLimits() => new(
            RenewCooldown.From(TimeSpan.FromMinutes(settings.RenewCooldownMinutes)),
            DailyMailCap.From(settings.MailsPerPharmacyPerDay));

        public RecipientAndSenderMailLimits ToRecipientAndSenderMailLimits() => new(
            RecipientCooldown.From(TimeSpan.FromMinutes(settings.RecipientCooldownMinutes)),
            DailyMailCap.From(settings.MailsPerSenderPerDay));
    }
}
