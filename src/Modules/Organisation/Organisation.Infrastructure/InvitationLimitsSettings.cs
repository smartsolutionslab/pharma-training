using System.ComponentModel.DataAnnotations;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// The invitation mail limits, bound from <c>Organisation:InvitationLimits</c> (docs/adr/0004): how often an invitation is
/// renewed and how many mails a pharmacy requests a UTC day, and across pharmacies how often an address is mailed and how
/// many mails a signed-in user requests a UTC day.
/// </summary>
public sealed class InvitationLimitsSettings
{
    public const string Section = "Organisation:InvitationLimits";

    private const int MostCooldownMinutes = 24 * 60;

    private const string Accepts = " accepts a whole number from {1} to {2}, or nothing for the default.";

    [Range(1, MostCooldownMinutes, ErrorMessage = "The setting " + OrganisationLimits.RenewCooldownMinutesKey + Accepts)]
    public int RenewCooldownMinutes { get; init; } = InvitationMailLimits.DefaultRenewCooldownMinutes;

    [Range(1, DailyMailCap.Maximum, ErrorMessage = "The setting " + OrganisationLimits.MailsPerPharmacyPerDayKey + Accepts)]
    public int MailsPerPharmacyPerDay { get; init; } = InvitationMailLimits.DefaultMailsPerPharmacyPerDay;

    [Range(1, MostCooldownMinutes, ErrorMessage = "The setting " + OrganisationLimits.RecipientCooldownMinutesKey + Accepts)]
    public int RecipientCooldownMinutes { get; init; } = RecipientAndSenderMailLimits.DefaultRecipientCooldownMinutes;

    [Range(1, DailyMailCap.Maximum, ErrorMessage = "The setting " + OrganisationLimits.MailsPerSenderPerDayKey + Accepts)]
    public int MailsPerSenderPerDay { get; init; } = RecipientAndSenderMailLimits.DefaultMailsPerSenderPerDay;
}
