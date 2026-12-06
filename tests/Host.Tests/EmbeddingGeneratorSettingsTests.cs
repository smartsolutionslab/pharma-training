using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Llm;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// An embeddings model without one of its settings fails like a chat model without one, with a
/// <see cref="ModelNotConfiguredException"/> naming the AppHost parameter, which the host answers with <c>503</c> (#616).
/// </summary>
public sealed class EmbeddingGeneratorSettingsTests
{
    [Theory]
    [InlineData("AzureOpenAI:Endpoint", "azure-openai-endpoint")]
    [InlineData("AzureOpenAI:ApiKey", "azure-openai-api-key")]
    [InlineData("AzureOpenAI:EmbeddingDeployment", "azure-openai-embedding-deployment")]
    public void A_missing_setting_fails_naming_its_parameter(
        string key,
        string parameter)
    {
        using var services = ServicesWithout(key);

        var thrown = Should.Throw<ModelNotConfiguredException>(
            () => services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>());

        thrown.Parameter.ShouldBe(parameter);
    }

    private static ServiceProvider ServicesWithout(string key)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AzureOpenAI:Endpoint"] = "https://unused.example",
            ["AzureOpenAI:ApiKey"] = "unused",
            ["AzureOpenAI:EmbeddingDeployment"] = "unused",
        };
        settings[key] = string.Empty;

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAzureOpenAIEmbeddingGenerator(configuration);
        return services.BuildServiceProvider();
    }
}
