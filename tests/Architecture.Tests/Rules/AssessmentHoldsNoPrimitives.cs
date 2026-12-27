namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class AssessmentHoldsNoPrimitives()
    : ModuleHoldsNoPrimitives(
        "Assessment",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.EventSourcedAggregate`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.IDomainEvent");
