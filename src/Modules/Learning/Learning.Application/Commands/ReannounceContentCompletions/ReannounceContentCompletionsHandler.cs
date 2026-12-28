using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceContentCompletions;

/// <summary>
/// One pass of Learning's announcement sweep (#277, docs/adr/0016). A report stores its ContentCompleted before it
/// commits the announcement; a crash or failure in between leaves the completion stored and never announced. Every
/// stored ContentCompleted without a marker, stored between the lookback and the grace period ago, is announced as the
/// report would have announced it (ContentCompletedV1, the same mapping), oldest first and at most a batch a pass, each
/// with its marker, keyed on the stream the event is stored in, in a commit of its own, and logged as a Warning naming
/// the stream and version. One that cannot be read or mapped is skipped, and the pass reads on past it: it reads a page
/// of a batch at a time, each after the last event it read, until it has announced a batch, reached the end of the
/// window or read AnnouncementSweepSettings.MostPagesPerPass pages (#337). The pass then logs one Warning for all it
/// skipped, naming how many, the first and the last, and the first failure's type (#360). Of two writers that
/// announce the same event (a replica's sweep, the late report), the marker's primary key lets one commit through; the
/// other throws, and the hosted service logs it. The pass has no failure of its own: anything else throws.
/// </summary>
public sealed partial class ReannounceContentCompletionsHandler(
    IUnannouncedContentCompletions unannounced,
    IAnnouncedEvents announced,
    ILearningUnitOfWork unitOfWork,
    [FromKeyedServices(typeof(ReannounceContentCompletions))] AnnouncementSweepSettings settings,
    TimeProvider time,
    ILogger<ReannounceContentCompletionsHandler> logger)
    : ICommandHandler<ReannounceContentCompletions, Result<Unit>>
{
    private const string EventType = nameof(Domain.LearningSessions.Events.ContentCompleted);

    public async Task<Result<Unit>> HandleAsync(
        ReannounceContentCompletions command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var now = time.GetUtcNow();
        var storedFrom = now - settings.Lookback;
        var storedUntil = now - settings.GracePeriod;
        var pages = UnannouncedEventPages.ReadAsync(
            (after, limit, token) => FindAsync(storedFrom, storedUntil, after, limit, token),
            settings.BatchSize,
            cancellationToken);
        var reannounced = 0;
        var unreadable = new UnreadableEvents(EventType);
        try
        {
            await foreach (var stored in pages)
            {
                var announcement = await AnnouncementOfAsync(stored, unreadable, cancellationToken);
                if (announcement is not { } announcementValue) continue;

                await unitOfWork.PublishAsync(announcementValue);
                announced.Add(stored.ToAnnouncedEvent(now));
                LogReannounced(logger, EventType, stored.StreamId, stored.StreamVersion, stored.StoredAt);
                await unitOfWork.CommitAsync(cancellationToken);
                reannounced++;
                if (reannounced == settings.BatchSize) break;
            }
        }
        finally
        {
            // One Warning for every event the pass skipped (#360), also when a failure ends the pass after it skipped some.
            unreadable.LogSummary(logger);
        }

        return Unit.Value;
    }

    /// <summary>
    /// The announcement of a stored completion, or none when it cannot be read or mapped: noted for the pass's one
    /// Warning and skipped, and the pass reads on past it. It keeps no marker, so every pass tries it again until the
    /// lookback. A database failure is no unreadable data: it ends the pass.
    /// </summary>
    private async Task<ContentCompletedV1?> AnnouncementOfAsync(
        UnannouncedEvent stored,
        UnreadableEvents unreadable,
        CancellationToken cancellationToken)
    {
        try
        {
            var completed = await unannounced.LoadAsync(stored, cancellationToken);
            return completed.ToIntegrationEvent();
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or DbException))
        {
            // Noted by its type alone: a message about the stored data may quote it, and it is about a learner.
            unreadable.Add(stored, exception);
            return null;
        }
    }

    private Task<IReadOnlyList<UnannouncedEvent>> FindAsync(
        DateTimeOffset storedFrom,
        DateTimeOffset storedUntil,
        long after,
        int limit,
        CancellationToken cancellationToken) =>
        unannounced.FindAsync(
            storedFrom.ToTimestamp(),
            storedUntil.ToTimestamp(),
            after.ToEventSequence(),
            limit.ToEventLimit(),
            cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Re-announced {EventType} of stream {StreamId} at version {StreamVersion}, stored at {StoredAt} without its announcement.")]
    private static partial void LogReannounced(
        ILogger logger,
        string eventType,
        Guid streamId,
        long streamVersion,
        DateTimeOffset storedAt);
}
