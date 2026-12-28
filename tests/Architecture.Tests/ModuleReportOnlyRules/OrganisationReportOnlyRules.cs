namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Organisation module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class OrganisationReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("OrganisationModelsHoldNoPrimitives", "0.15.0"),
        ("OrganisationOnlyMappingsBuildDtos", "0.13.0"),
        ("OrganisationQueriesHoldNoPrimitives", "0.15.0"),
    ];
}
