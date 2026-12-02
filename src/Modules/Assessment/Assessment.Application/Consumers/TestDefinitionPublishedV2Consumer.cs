using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>Red-first stub (#547, T12): the engineer implements it.</summary>
public sealed class TestDefinitionPublishedV2Consumer(ITestDefinitionCopies definitions, IAssessmentUnitOfWork unitOfWork, IClaimCheckReads claimChecks)
{
    private readonly ITestDefinitionCopies definitions = definitions;
    private readonly IAssessmentUnitOfWork unitOfWork = unitOfWork;
    private readonly IClaimCheckReads claimChecks = claimChecks;

    public Task HandleAsync(TestDefinitionPublishedV2 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{definitions}{unitOfWork}{claimChecks}");
}
