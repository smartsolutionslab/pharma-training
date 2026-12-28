namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class CertificationHoldsNoPrimitives()
    : ModuleHoldsNoPrimitives(
        "Certification",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
