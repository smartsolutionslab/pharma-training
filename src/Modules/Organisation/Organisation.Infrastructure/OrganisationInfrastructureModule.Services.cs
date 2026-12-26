using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class OrganisationInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration) =>
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration)
            // Organisation mails its invitations, so it registers the mail sender and the links into the web app itself;
            // its host says so with <SendsMail>, from which the AppHost gives it the mail settings (docs/adr/0004).
            .AddModuleMail(configuration)
            .AddSingleton(OrganisationLimits.InvitationMailsFrom(configuration))
            .AddSingleton(OrganisationLimits.RecipientAndSenderMailsFrom(configuration))
            .AddSingleton(OrganisationLimits.ErasureAlertFrom(configuration))
            // Organisation deletes an erased person's Keycloak account (#115 slice 6, docs/adr/0041): its host says so
            // with <ManagesAccounts>, from which the AppHost gives it Keycloak:Accounts, checked at start-up. A host
            // without that section (a test host) still builds the erasure consumers; their first account call fails
            // naming the setting.
            .AddKeycloakAccounts(configuration)
            // The per-user limit on accepting invitations, read once here like the lines above (docs/adr/0004,
            // docs/adr/0020).
            .AddUserRateLimit(OrganisationLimits.AcceptFrom(configuration));
}
