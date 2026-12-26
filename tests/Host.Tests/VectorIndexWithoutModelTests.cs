using Microsoft.Extensions.Configuration;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Llm;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A host without embeddings settings registers the vector indexes and the embeddings generator as every service host
/// does, and a module's index still resolves, so whatever takes it (a consumer, a store) resolves too: the missing model
/// fails only the first operation that needs it, with the <see cref="ModelNotConfiguredException"/> its callers catch
/// (#616). Nothing here connects: the connection string names no server that is asked.
/// </summary>
public sealed class VectorIndexWithoutModelTests
{
    [Fact]
    public void A_modules_index_resolves_without_an_embeddings_model()
    {
        using var services = ServicesWithoutModel();

        var resolve = () => services.GetRequiredService<ModuleVectorIndex<UnmodelledDbContext>>();

        resolve.ShouldNotThrow();
    }

    [Fact]
    public async Task Indexing_without_an_embeddings_model_fails_naming_the_missing_parameter()
    {
        using var services = ServicesWithoutModel();
        var index = services.GetRequiredService<ModuleVectorIndex<UnmodelledDbContext>>();

        var thrown = await Should.ThrowAsync<ModelNotConfiguredException>(() => index.IndexAsync(
            "course/1",
            "a passage",
            TestContext.Current.CancellationToken));

        thrown.Parameter.ShouldBe("azure-openai-endpoint");
    }

    [Fact]
    public async Task Replacing_without_an_embeddings_model_fails_naming_the_missing_parameter()
    {
        using var services = ServicesWithoutModel();
        var index = services.GetRequiredService<ModuleVectorIndex<UnmodelledDbContext>>();

        var thrown = await Should.ThrowAsync<ModelNotConfiguredException>(() => index.ReplaceAsync(
            "course/",
            [new IndexedText("course/1", "a passage")],
            TestContext.Current.CancellationToken));

        thrown.Parameter.ShouldBe("azure-openai-endpoint");
    }

    [Fact]
    public async Task Searching_without_an_embeddings_model_fails_naming_the_missing_parameter()
    {
        using var services = ServicesWithoutModel();
        var index = services.GetRequiredService<ModuleVectorIndex<UnmodelledDbContext>>();

        var thrown = await Should.ThrowAsync<ModelNotConfiguredException>(() => index.SearchAsync(
            "a question",
            5,
            TestContext.Current.CancellationToken));

        thrown.Parameter.ShouldBe("azure-openai-endpoint");
    }

    /// <summary>The registrations every service host makes (its Program.cs), with a database but without the model's endpoint.</summary>
    private static ServiceProvider ServicesWithoutModel()
    {
        var initialData = new Dictionary<string, string?>
        {
            ["ConnectionStrings:database"] = "Host=unused.invalid",
            ["AzureOpenAI:ApiKey"] = "unused",
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(initialData)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAzureOpenAIEmbeddingGenerator(configuration);
        services.AddModuleVectorIndexes(configuration);
        return services.BuildServiceProvider();
    }
}
