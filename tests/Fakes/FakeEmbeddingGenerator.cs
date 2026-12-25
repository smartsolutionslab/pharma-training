using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Tests.Fakes;

/// <summary>
/// The embeddings model in tests: every word of a text, split at white space and compared without case, adds one to
/// the dimension its hash picks, and the vector is scaled to length one. Texts that share words are near in cosine
/// distance, and the same text always has the same vector. No test calls a real model.
/// </summary>
public sealed class FakeEmbeddingGenerator(int dimensions) : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly EmbeddingGeneratorMetadata metadata = new(
        "fake",
        defaultModelId: "fake-embeddings",
        defaultModelDimensions: dimensions);

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Ensure.That(values).IsNotNull();

        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(values.Select(value => new Embedding<float>(Embed(value)))));
    }

    public object? GetService(
        Type serviceType,
        object? serviceKey = null)
    {
        Ensure.That(serviceType).IsNotNull();

        if (serviceKey is not null) return null;

        if (serviceType == typeof(EmbeddingGeneratorMetadata)) return metadata;

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
    }

    /// <summary>
    /// A word this model cannot tell from <paramref name="word"/>, itself one word (#779): a text of one word adds one to
    /// the dimension its hash picks, so another word whose hash picks the same embeds to the very same vector, and a
    /// passage of fewer words that holds it lies nearer to the word than a passage that holds the word itself. It starts
    /// with <c>Zwilling</c> and a Guid, so it never is the word, nor a word of any other test.
    /// </summary>
    public string TwinOf(string word)
    {
        Ensure.That(word).IsNotNullOrWhiteSpace().Satisfies(
            value => !value.Any(char.IsWhiteSpace),
            "A twin is found for one word, without white space.");

        var dimension = DimensionOf(word);
        var attempts = 100 * dimensions;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var candidate = $"Zwilling{Guid.CreateVersion7():N}";
            if (DimensionOf(candidate) == dimension) return candidate;
        }

        throw new InvalidOperationException($"None of {attempts} words embeds as {word} does.");
    }

    /// <summary>FNV-1a over the word's characters: the same on every run and machine, unlike string.GetHashCode.</summary>
    private static uint Hash(string word)
    {
        var hash = 2166136261u;
        foreach (var character in word)
        {
            hash = (hash ^ character) * 16777619u;
        }

        return hash;
    }

    /// <summary>The dimension a word adds to, compared without case as <see cref="Embed"/> compares it.</summary>
    private uint DimensionOf(string word) => Hash(word.ToUpperInvariant()) % (uint)dimensions;

    private float[] Embed(string text)
    {
        var vector = new float[dimensions];
        foreach (var word in text.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            vector[DimensionOf(word)] += 1;
        }

        var length = MathF.Sqrt(vector.Sum(component => component * component));
        if (length > 0)
        {
            for (var index = 0; index < vector.Length; index++)
            {
                vector[index] /= length;
            }
        }

        return vector;
    }
}
