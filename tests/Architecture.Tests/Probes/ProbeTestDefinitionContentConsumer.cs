using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A consumer outside Assessment that takes the test definition document, which holds every question's solution (#547).</summary>
public sealed class ProbeTestDefinitionContentConsumer
{
    public TestDefinitionContentV1? Stored { get; private set; }

    public void Store(TestDefinitionContentV1 document) => Stored = document;
}
