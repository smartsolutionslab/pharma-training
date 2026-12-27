namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class OrganisationHoldsNoPrimitives()
    : ModuleHoldsNoPrimitives(
        "Organisation",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
