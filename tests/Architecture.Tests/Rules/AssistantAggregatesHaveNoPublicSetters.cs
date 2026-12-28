namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class AssistantAggregatesHaveNoPublicSetters()
    : ModuleAggregatesHaveNoPublicSetters(
        "Assistant",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1");
