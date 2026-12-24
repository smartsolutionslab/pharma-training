using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.PurgeErasedCertificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Infrastructure.Documents;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class CertificationInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddDatabaseErrorDetailGuard(configuration)
            // The create-only blob writes the certificate's PDF is stored with come from here too.
            .AddModuleBlobStorage(configuration)
            // The per-address limit on public verification, read once here: a value the host cannot read stops it at
            // startup (docs/adr/0029).
            .AddUserRateLimit(CertificationVerificationLimits.From(configuration))
            // The purge of erased persons' retained certificates no pharmacy keeps any longer (#115, slice 5), every
            // interval read here once: a value the host cannot read stops it at startup.
            .AddPeriodicCommand<PurgeErasedCertificates>(ErasedCertificatePurgeSettings.From(configuration).Interval)
            // Removes the dead letters and handled envelopes of an erased person's membership messages that arrive after
            // the erasure's purge (#439, docs/adr/0036), and those of a membership message its consumers dropped, under
            // Certification:ErasedPersonMessageSweep.
            .AddErasedPersonMessageSweep(
                configuration,
                "Certification",
                CertificationDbContext.Schema,
                PersonalMessages.Types);

        // The certificate's PDF (#50, docs/adr/0030): the renderer, which has no DbContext and so is no store found by
        // convention, and the links into the web app for the verification link it prints (Frontend:BaseUrl, which the
        // AppHost gives a host whose project says <LinksToFrontend>). Certification sends no mail, so it takes the links
        // alone, without AddModuleMail's SMTP settings. TryAdd returns nothing, so these two end the chain.
        services.TryAddSingleton<ICertificateRenderer, CertificatePdfRenderer>();
        services.TryAddSingleton<IFrontendLinks>(_ => new FrontendLinks(configuration));
    }
}
