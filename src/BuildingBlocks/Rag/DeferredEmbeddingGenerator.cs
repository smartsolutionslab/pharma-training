using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

/// <summary>
/// The project's embeddings generator as <see cref="ModuleVectorIndex{TContext}"/> takes it from the container: it asks
/// for the registered generator only when it embeds. Resolving that generator reads the model's settings and fails with
/// <c>ModelNotConfiguredException</c> when one is missing, so an index that took it directly could not be constructed in
/// a host without a model, nor could anything that takes the index (a consumer, a store), and the exception its callers
/// catch would never reach them (#616). Through this, a module's index always resolves and the missing model fails the
/// first <c>IndexAsync</c>, <c>ReplaceAsync</c> or <c>SearchAsync</c>. It is no second generator: it asks for the one
/// registration every call, which the container keeps once it has been made, and never disposes it.
/// </summary>
[ResolvesAtRunTime("the generator is made at the first embedding, so that a host without a model still starts")]
internal sealed class DeferredEmbeddingGenerator(Func<IEmbeddingGenerator<string, Embedding<float>>> generator)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        generator().GenerateAsync(
            values,
            options,
            cancellationToken);

    public object? GetService(
        Type serviceType,
        object? serviceKey = null) =>
        generator().GetService(
            serviceType,
            serviceKey);

    public void Dispose()
    {
        // The container owns the generator this asks for, and disposes it.
    }
}
