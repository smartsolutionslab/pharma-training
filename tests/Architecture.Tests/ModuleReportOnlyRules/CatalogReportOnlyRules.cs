namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Catalog module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class CatalogReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("CatalogOnlyMappingsBuildDtos", "0.13.0"),
    ];
}
