namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class LearningAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Learning",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing.EventSourcedAggregate`1");
