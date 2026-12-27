namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Compliance module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class ComplianceReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("ComplianceModelsHoldNoPrimitives", "0.15.0"),
        ("ComplianceOnlyMappingsBuildDtos", "0.13.0"),
        ("ComplianceQueriesHoldNoPrimitives", "0.15.0"),
    ];
}
