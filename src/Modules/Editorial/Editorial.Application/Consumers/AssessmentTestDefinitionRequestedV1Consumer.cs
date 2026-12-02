using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>Red-first stub (#547, T12): the engineer implements it.</summary>
public sealed class AssessmentTestDefinitionRequestedV1Consumer(IDispatcher dispatcher)
{
    private readonly IDispatcher dispatcher = dispatcher;

    public Task HandleAsync(AssessmentTestDefinitionRequestedV1 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException(dispatcher.ToString());
}
