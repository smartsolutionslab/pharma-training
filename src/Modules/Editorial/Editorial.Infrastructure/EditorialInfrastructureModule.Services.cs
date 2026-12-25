using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.PdfText;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;

/// <summary>The module's own services in its Infrastructure layer (the generator's ADR-0023).</summary>
public static partial class EditorialInfrastructureModule
{
    static partial void AddOwnServices(
        IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddDatabaseErrorDetailGuard(configuration)
            .AddModuleBlobStorage(configuration)
            // Read once, here: a value the host cannot read stops it at startup, never on a publish (ADR 0007).
            .AddSingleton(EditorialSettings.ReviewFrom(configuration))
            // Reads a recorded PDF's page text: one bounded extractor over PdfPig, so its slots bound the whole host
            // (#316), with its limit and deadline read once here like the line above. Convention registers only the
            // stores taking the DbContext.
            .AddSingleton(EditorialSettings.PdfTextFrom(configuration))
            .AddSingleton<IPdfTextParser, PdfPigTextExtractor>()
            .AddSingleton<IPdfTextExtractor, BoundedPdfTextExtractor>();

        // The per-editor limits on the endpoints that call the model, read once here like the lines above (docs/adr/0020).
        foreach (var limit in EditorialModelLimits.From(configuration))
        {
            services.AddUserRateLimit(limit);
        }
    }
}
