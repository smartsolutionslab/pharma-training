namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class CatalogAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Catalog",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
