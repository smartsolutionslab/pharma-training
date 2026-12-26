namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.ModuleReportOnlyRules;

/// <summary>The Certification module's rules fabric ships report-only (its ADR-0021). fabric writes this file; never edit it.</summary>
public sealed class CertificationReportOnlyRules : IModuleReportOnlyRules
{
    public IReadOnlyList<(string Rule, string Release)> EnforcedFrom { get; } =
    [
        ("CertificationOnlyMappingsBuildDtos", "0.13.0"),
    ];
}
