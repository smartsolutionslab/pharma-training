using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests;

public class ComplianceModuleTests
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

        new ComplianceModule().AddServices(
            services,
            configuration);
        var buildContainer = () => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }).Dispose();

        Should.NotThrow(buildContainer);
    }

    /// <summary>The handler is discovered by convention, never registered by hand, as the one handler of its command.</summary>
    [Fact]
    public void Assigning_a_course_is_handled_by_its_discovered_handler()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();

        new ComplianceModule().AddServices(services, configuration);

        services.Where(service => service.ServiceType == typeof(ICommandHandler<AssignCourse, Result<ComplianceCourseAssignmentDto, ApiError>>))
            .ShouldHaveSingleItem()
            .ImplementationType.ShouldBe(typeof(AssignCourseHandler));
    }
}
