namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class CertificationAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Certification",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
