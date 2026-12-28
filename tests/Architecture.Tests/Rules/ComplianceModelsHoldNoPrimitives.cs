namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class ComplianceModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Compliance",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
