namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class CatalogModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Catalog",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
