using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Indexes in an async method, whose state machine is compiler-generated, and says nothing about who may see it.</summary>
public sealed class ProbeUnmarkedIndexer(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public async Task IndexChapterAsync(
        string key,
        string text,
        CancellationToken cancellationToken)
    {
        await index.IndexAsync(key, text, cancellationToken);
    }
}
