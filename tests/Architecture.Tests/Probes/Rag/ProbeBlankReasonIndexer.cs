using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Indexes and declares that every caller may see it, without saying why.</summary>
[IndexesWhatEveryCallerMaySee("")]
public sealed class ProbeBlankReasonIndexer(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public async Task IndexChapterAsync(
        string key,
        string text,
        CancellationToken cancellationToken)
    {
        await index.IndexAsync(key, text, cancellationToken);
    }
}
