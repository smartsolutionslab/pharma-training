using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>
/// Learning asked for a published version's content again (#547, docs/adr/0054): dispatches
/// <c>ReleaseCourseVersionContent</c>. Not implemented yet: red first.
/// </summary>
public sealed class LearningCourseVersionContentRequestedV1Consumer(IDispatcher dispatcher)
{
    private readonly IDispatcher dispatcher = dispatcher;

    public Task HandleAsync(LearningCourseVersionContentRequestedV1 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
