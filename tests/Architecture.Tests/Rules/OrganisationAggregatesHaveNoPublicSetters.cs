namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class OrganisationAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Organisation",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
