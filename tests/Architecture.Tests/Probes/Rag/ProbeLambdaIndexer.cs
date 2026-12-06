using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.Rag;

/// <summary>Indexes inside a lambda and says nothing about who may see it.</summary>
public sealed class ProbeLambdaIndexer(ModuleVectorIndex<ProbeLibraryDbContext> index)
{
    public Func<string, string, CancellationToken, Task> Indexing()
    {
        // The lambda captures a local, not this, so the compiler puts it in a closure type nested in this one.
        var target = index;
        return (key, text, cancellationToken) => target.IndexAsync(key, text, cancellationToken);
    }
}
