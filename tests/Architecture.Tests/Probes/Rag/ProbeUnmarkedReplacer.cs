using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Replaces what a key prefix holds in an async method, and says nothing about who may see it.</summary>
public sealed class ProbeUnmarkedReplacer(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public async Task ReplaceChaptersAsync(
        string keyPrefix,
        IReadOnlyList<IndexedText> chapters,
        CancellationToken cancellationToken)
    {
        await index.ReplaceAsync(keyPrefix, chapters, cancellationToken);
    }
}
