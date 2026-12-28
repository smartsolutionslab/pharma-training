namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class AssistantModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Assistant",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
