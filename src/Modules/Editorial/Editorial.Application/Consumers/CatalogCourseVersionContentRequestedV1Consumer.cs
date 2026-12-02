using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>
/// Catalog asked for a published version's content again (#547, docs/adr/0054): dispatches
/// <c>ReleaseCourseVersionContent</c>. Not implemented yet: red first.
/// </summary>
public sealed class CatalogCourseVersionContentRequestedV1Consumer(IDispatcher dispatcher)
{
    private readonly IDispatcher dispatcher = dispatcher;

    public Task HandleAsync(CatalogCourseVersionContentRequestedV1 message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
