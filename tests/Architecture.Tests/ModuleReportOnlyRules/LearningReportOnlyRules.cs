namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Learning module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class LearningReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("LearningModelsHoldNoPrimitives", "0.15.0"),
        ("LearningOnlyMappingsBuildDtos", "0.13.0"),
        ("LearningQueriesHoldNoPrimitives", "0.15.0"),
    ];
}
