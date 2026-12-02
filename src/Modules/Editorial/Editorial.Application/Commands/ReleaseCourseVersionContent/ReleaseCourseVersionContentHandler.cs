using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;

/// <summary>
/// Releases a published version's content again (#547, docs/adr/0054): superseded and retired versions included; an
/// unknown or never published version is logged as a warning and nothing is sent. Stub: not implemented yet.
/// </summary>
public sealed class ReleaseCourseVersionContentHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IBlobWrites writes,
    IBlobUrls urls,
    ILogger<ReleaseCourseVersionContentHandler> logger)
    : ICommandHandler<ReleaseCourseVersionContent, Result<Unit, ApiError>>
{
    public Task<Result<Unit, ApiError>> HandleAsync(ReleaseCourseVersionContent command, CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();
        Ensure.That(versions).IsNotNull();
        Ensure.That(unitOfWork).IsNotNull();
        Ensure.That(writes).IsNotNull();
        Ensure.That(urls).IsNotNull();
        Ensure.That(logger).IsNotNull();
        throw new NotImplementedException("#547 T5: release the version's content again.");
    }
}
