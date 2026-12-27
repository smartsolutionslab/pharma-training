namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Editorial module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class EditorialReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("EditorialModelsHoldNoPrimitives", "0.15.0"),
        ("EditorialOnlyMappingsBuildDtos", "0.13.0"),
        ("EditorialQueriesHoldNoPrimitives", "0.15.0"),
    ];
}
