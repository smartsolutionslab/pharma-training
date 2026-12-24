using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;

/// <summary>The module's own services in its Api layer (the generator's ADR-0023).</summary>
public static partial class EditorialApiModule
{
    static partial void AddOwnServices(IServiceCollection services) =>
        // A chapter's PdfText is nullable; its enum's values in the OpenAPI document are not.
        EditorialPdfTextSchema.Describe(services);
}
