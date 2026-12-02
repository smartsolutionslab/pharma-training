using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A consumer of test definition V2 outside Assessment, which would reach every question's solution through its claim check (#547).</summary>
public static class ProbeTestDefinitionV2Consumer
{
    public static void Handle(TestDefinitionPublishedV2 message) => Ensure.That(message).IsNotNull();
}
