namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class ComplianceAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Compliance",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
