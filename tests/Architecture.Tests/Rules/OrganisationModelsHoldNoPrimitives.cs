namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

public sealed class OrganisationModelsHoldNoPrimitives()
    : ModuleModelsHoldNoPrimitives(
        "Organisation",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1",
        "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.IDomainEvent");
