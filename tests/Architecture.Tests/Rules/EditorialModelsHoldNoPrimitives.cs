namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class EditorialModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Editorial",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
