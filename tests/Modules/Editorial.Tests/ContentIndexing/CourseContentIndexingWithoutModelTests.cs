using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentIndexing;

/// <summary>
/// #616 (D6), through the host's own registrations: without embeddings settings, the index consumer resolves from the
/// message's scope with the real index over the real <c>ModuleVectorIndex</c>, and a request logs one warning naming the
/// course and completes instead of failing to be retried and dead-lettered. Only the course versions are kept in memory,
/// so nothing connects to a database or a model.
/// </summary>
public class CourseContentIndexingWithoutModelTests
{
    [Fact]
    public async Task A_request_without_embeddings_settings_logs_one_warning_naming_the_course_and_completes()
    {
        var published = Published("Hygiene 2027");
        var store = new InMemoryCourseVersionStore();
        store.Stored.Add(published);
        await using var services = HostWithoutModel(store);
        await using var scope = services.CreateAsyncScope();

        var consumer = ActivatorUtilities.CreateInstance<CourseContentIndexRequestedV1Consumer>(scope.ServiceProvider);
        var courseContentIndexRequested = new CourseContentIndexRequestedV1(published.Course.Value)
        {
            Metadata = new EventMetadata(
                Guid.CreateVersion7(),
                new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero))
        };
        await consumer.HandleAsync(courseContentIndexRequested, TestContext.Current.CancellationToken);

        var line = services.GetFakeLogCollector()
            .GetSnapshot()
            .Where(record => record.Category == typeof(CourseContentIndexRequestedV1Consumer).FullName)
            .ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Warning);
        line.Message.ShouldContain(published.Course.Value.ToString());
    }

    /// <summary>
    /// The Editorial host's registrations (its Program.cs and the module), with a connection string no test connects to
    /// and no AzureOpenAI settings; the course versions are the given store's.
    /// </summary>
    private static ServiceProvider HostWithoutModel(InMemoryCourseVersionStore store)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=unused.invalid" })
            .Build();
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddAzureOpenAIEmbeddingGenerator(configuration);
        services.AddModuleVectorIndexes(configuration);
        services.AddDispatcher();
        // The host registers the project's IChatClient; a module's test stands in for it and never calls a real model.
        services.AddSingleton<IChatClient>(_ => new FakeChatClient("unused"));
        new EditorialModule().AddServices(services, configuration);
        services.RemoveAll<ICourseVersionStore>();
        services.AddSingleton<ICourseVersionStore>(store);
        return services.BuildServiceProvider();
    }
}
