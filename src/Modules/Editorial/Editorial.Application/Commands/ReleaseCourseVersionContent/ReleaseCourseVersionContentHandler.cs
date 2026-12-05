using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;

/// <summary>
/// Releases a published version's content again (#547, docs/adr/0054): superseded and retired versions included, since a
/// consumer may still be catching up on one. The content and test definition documents are written under their hashes
/// (already there, as a rule) and a read URL signed now on each, before the first publish opens the outbox's
/// transaction; then the version's <c>CourseVersionPublishedV3</c> and <c>TestDefinitionPublishedV2</c> alone are
/// published and committed together. Nothing tracked changes, so the commit cannot lose a
/// race. An unknown or never published version is logged as a warning and answers success with nothing sent: a retry
/// cannot change it.
/// </summary>
public sealed partial class ReleaseCourseVersionContentHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IBlobWrites writes,
    IBlobUrls urls,
    ILogger<ReleaseCourseVersionContentHandler> logger)
    : ICommandHandler<ReleaseCourseVersionContent, Result<Unit, ApiError>>
{
    public async Task<Result<Unit, ApiError>> HandleAsync(
        ReleaseCourseVersionContent command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var found = await versions.FindAsync(command.Version, cancellationToken);
        if (!found.HasValue || found.Value.PublishedAt is null)
        {
            NotPublished(logger, command.Version.Value);
            return Success(Unit.Value);
        }

        var version = found.Value;
        var (content, questions) = await new PublishedContent(writes, urls).ReleaseAsync(version, cancellationToken);
        await unitOfWork.PublishAsync(version.ToCourseVersionPublishedV3(content));
        await unitOfWork.PublishAsync(version.ToTestDefinitionPublishedV2(questions));
        await unitOfWork.CommitAsync(cancellationToken);
        return Success(Unit.Value);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The content of course version {Version} was asked for again, but Editorial never published that version; nothing sent.")]
    private static partial void NotPublished(
        ILogger logger,
        Guid version);
}
