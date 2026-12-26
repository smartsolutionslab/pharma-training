using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

namespace Microsoft.Extensions.DependencyInjection;

public static class OrganisationLimitsRegistration
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers the invitation mail limits and the erasure alert from the host's configuration, checked when the host
        /// starts (docs/adr/0004, #514): a value out of range stops it, naming the key; an absent or blank one is its
        /// default.
        /// </summary>
        public IServiceCollection AddOrganisationLimits(IConfiguration configuration)
        {
            Ensure.That(services).IsNotNull();
            Ensure.That(configuration).IsNotNull();

            var limits = WithDefaults(configuration);
            services.AddValidatedSettings<InvitationLimitsSettings>(limits, InvitationLimitsSettings.Section);

            var ownerAddress = configuration[OrganisationLimits.OwnerAddressKey];
            services.AddValidatedSettings<ErasureAlertLimitsSettings>(limits, ErasureAlertLimitsSettings.Section)
                .Validate(
                    alert => alert.HasWindowInRange(),
                    $"The setting {OrganisationLimits.ErasureAlertWindowKey} accepts a duration from 00:01:00 to 1.00:00:00, or nothing for the default.")
                .Validate(
                    _ => string.IsNullOrWhiteSpace(ownerAddress) || EmailAddress.TryFrom(ownerAddress, out var _),
                    $"The setting {OrganisationLimits.OwnerAddressKey} accepts an email address, or nothing for no owner's alert mail.");

            return services
                .AddSingleton(provider =>
                    provider.GetRequiredService<IOptions<InvitationLimitsSettings>>().Value.ToInvitationMailLimits())
                .AddSingleton(provider =>
                    provider.GetRequiredService<IOptions<InvitationLimitsSettings>>().Value.ToRecipientAndSenderMailLimits())
                .AddSingleton(provider =>
                    provider.GetRequiredService<IOptions<ErasureAlertLimitsSettings>>().Value.ToErasureAlertSettings(ownerAddress));
        }
    }

    // AddValidatedSettings refuses a section with a value missing, and every limit here may be left out or blank.
    private static IConfiguration WithDefaults(IConfiguration configuration)
    {
        var invitations = new InvitationLimitsSettings();
        var alert = new ErasureAlertLimitsSettings();
        Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase)
        {
            [OrganisationLimits.RenewCooldownMinutesKey] = Text(invitations.RenewCooldownMinutes),
            [OrganisationLimits.MailsPerPharmacyPerDayKey] = Text(invitations.MailsPerPharmacyPerDay),
            [OrganisationLimits.RecipientCooldownMinutesKey] = Text(invitations.RecipientCooldownMinutes),
            [OrganisationLimits.MailsPerSenderPerDayKey] = Text(invitations.MailsPerSenderPerDay),
            [OrganisationLimits.ErasureAlertThresholdKey] = Text(alert.Threshold),
            [OrganisationLimits.ErasureAlertWindowKey] = alert.Window,
        };
        foreach (var key in values.Keys.ToList())
        {
            if (configuration[key] is { } value && !string.IsNullOrWhiteSpace(value))
            {
                values[key] = value;
            }
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
