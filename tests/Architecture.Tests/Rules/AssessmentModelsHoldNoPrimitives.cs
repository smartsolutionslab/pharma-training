namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class AssessmentModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Assessment",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.EventSourcedAggregate`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.IDomainEvent");
