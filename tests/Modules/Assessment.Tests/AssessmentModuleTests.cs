using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests;

public class AssessmentModuleTests
{
    /// <summary>Starts from what every host provides (logging), adds the module, and validates every registration.</summary>
    [Fact]
    public void The_module_can_resolve_every_service_it_registers()
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();

        // The host adds Wolverine, whose outbox every unit of work takes by constructor; registered here, never started.
        Wolverine.HostBuilderExtensions.AddWolverine(
            services,
            options => Wolverine.EntityFrameworkCore.WolverineEntityCoreExtensions.UseEntityFrameworkCoreTransactions(options));
        // The host provides the dispatcher, which a handler running an agent takes to send the agent's tool calls.
        services.AddDispatcher();

        // The host registers every module's vector index and the project's IEmbeddingGenerator; a module's test stands in for the generator and never calls a real model.
        services.AddModuleVectorIndexes(configuration);
        services.AddSingleton<Microsoft.Extensions.AI.IEmbeddingGenerator<string, Microsoft.Extensions.AI.Embedding<float>>>(_ => new SmartSolutionsLab.PharmaTraining.Tests.Fakes.FakeEmbeddingGenerator(SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag.VectorTables.Dimensions));
        // The host registers the project's IChatClient; a module's test stands in for it and never calls a real model.
        services.AddSingleton<Microsoft.Extensions.AI.IChatClient>(_ => new SmartSolutionsLab.PharmaTraining.Tests.Fakes.FakeChatClient("unused"));

        new AssessmentModule().AddServices(
            services,
            configuration);
        var buildContainer = () => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }).Dispose();

        Should.NotThrow(buildContainer);
    }
}
