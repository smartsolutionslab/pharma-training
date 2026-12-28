namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class CertificationModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Certification",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
