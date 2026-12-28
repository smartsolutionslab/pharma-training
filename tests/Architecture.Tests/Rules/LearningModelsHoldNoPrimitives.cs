namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class LearningModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Learning",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.EventSourcedAggregate`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.IDomainEvent");
