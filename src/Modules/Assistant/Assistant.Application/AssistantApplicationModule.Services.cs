using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The module's own services in its Application layer (the generator's ADR-0023).</summary>
public static partial class AssistantApplicationModule
{
    static partial void AddOwnServices(IServiceCollection services) =>
        // What the request knows about the panel's run, shared by its handler and the tools it sends (#662).
        services.AddScoped<AssistantRun>();
}
