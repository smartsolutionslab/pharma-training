namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class EditorialAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Editorial",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
