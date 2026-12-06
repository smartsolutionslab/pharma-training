using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Indexes and says why every caller may see what it indexes.</summary>
[IndexesWhatEveryCallerMaySee("Probe chapters are public")]
public sealed class ProbeMarkedIndexer(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public async Task IndexChapterAsync(
        string key,
        string text,
        CancellationToken cancellationToken)
    {
        await index.IndexAsync(key, text, cancellationToken);
    }
}
