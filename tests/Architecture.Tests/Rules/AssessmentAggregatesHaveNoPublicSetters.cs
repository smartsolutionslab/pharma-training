namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class AssessmentAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Assessment",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.EventSourcedAggregate`1");
