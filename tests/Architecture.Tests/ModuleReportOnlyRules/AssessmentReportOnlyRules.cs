namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Assessment module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class AssessmentReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("AssessmentModelsHoldNoPrimitives", "0.15.0"),
        ("AssessmentOnlyMappingsBuildDtos", "0.13.0"),
        ("AssessmentQueriesHoldNoPrimitives", "0.15.0"),
    ];
}
