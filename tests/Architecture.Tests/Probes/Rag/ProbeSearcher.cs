using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Only searches the index, so it adds nothing a caller could see.</summary>
public sealed class ProbeSearcher(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public async Task<IReadOnlyList<RetrievedPassage>> SearchChaptersAsync(
        string question,
        CancellationToken cancellationToken) =>
        await index.SearchAsync(question, 5, cancellationToken);
}
