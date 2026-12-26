namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Assistant module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class AssistantReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("AssistantOnlyMappingsBuildDtos", "0.13.0"),
    ];
}
