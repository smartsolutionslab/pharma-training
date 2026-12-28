using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReportProgress;

/// <summary>
/// Records the reported progress on the learner's own session. Only an active member of any pharmacy may report it
/// (docs/adr/0017, #242): anyone else, a former member on their own session included, is refused with
/// learning.membership-missing before the session is loaded, and nothing is stored, so a non-member is refused alike
/// for any well-formed session id. The endpoint answers before the handler runs: an empty session id, a bad percent or
/// a bad chapter with 400. The check reads Learning's eventually consistent copy of the memberships, so a report
/// processed while an ending is still on its way may land, the window ADR 0017 accepts, as for starting a session.
/// For an active member another person's session is not found, like an unknown one. A report that adds nothing stores
/// nothing. The session's events are committed together with the ContentCompletedV1 its ContentCompleted, raised once per
/// cycle, is announced as, and with the announced completion's marker (#277), so the module's announcement sweep
/// (ReannounceContentCompletions, docs/adr/0016) never announces it again. A report that lost the append race to another one answers
/// learning.session-changed and publishes nothing; the server does not retry it. A video report faster than playback,
/// judged against the duration in Learning's copy of the session's version, answers learning.progress-too-fast and
/// stores nothing (ADR 0024).
/// </summary>
public sealed partial class ReportProgressHandler(
    IMembershipCopies memberships,
    ILearningAggregateStore store,
    ILearningUnitOfWork unitOfWork,
    IAnnouncedEvents announced,
    ICourseVersionCopies versions,
    TimeProvider time,
    ILogger<ReportProgressHandler> logger)
    : ICommandHandler<ReportProgress, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        ReportProgress command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        // Only an active member reports progress (docs/adr/0017); it is checked before the session is loaded, so a
        // non-member is refused alike for any well-formed id and learns nothing of the sessions Learning holds.
        var access = await LearnerAccess.RequireActiveMemberAsync(memberships, command.Learner, cancellationToken);
        if (access is ApiError error) return error;

        var loaded = await store.LoadAsync<LearningSession>(command.Session, cancellationToken);
        if (loaded is not { } session || session.Learner != command.Learner)
        {
            return LearningSessionFailures.SessionNotFound(command.Session);
        }

        var duration = await versions.FindVideoDurationAsync(session.CourseVersion, command.Chapter, cancellationToken);
        var now = Timestamp.From(time.GetUtcNow());
        var recorded = session.RecordProgress(command.Chapter, command.Progress, duration, now);
        if (recorded is RecordProgressError refusal) return LearningSessionFailures.From(refusal);

        // Saving clears the pending events, so what is announced is taken before, with the version Marten stores each
        // at: the session's version before the save plus its place among the pending events, counted from 1.
        var sourced = (IEventSourced)session;
        var pending = sourced.PendingEvents;
        if (pending.Count == 0) return Unit.Value;

        var completed = pending
            .Select((pendingEvent, index) => (Event: pendingEvent, StreamVersion: sourced.Version + index + 1))
            .Where(stored => stored.Event is ContentCompleted)
            .Select(stored => (Completed: (ContentCompleted)stored.Event, stored.StreamVersion))
            .ToList();
        // Of two reports that loaded the same version of the stream, only one append lands; the other one stores and
        // announces nothing.
        await store.SaveAsync(session, cancellationToken);

        // Each announcement and its marker are committed with the event they announce, so the sweep never announces it again.
        foreach (var (content, streamVersion) in completed)
        {
            await unitOfWork.PublishAsync(content.ToIntegrationEvent());
            var marker = new AnnouncedEvent
            {
                StreamId = command.Session,
                StreamVersion = StreamVersion.From(streamVersion),
                AnnouncedAt = now,
            };
            announced.Add(marker);
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return LearningSessionFailures.LostRace(race, command.Session);
        if (completed.Count > 0)
        {
            LogContentCompleted(logger, command.Session.Value);
        }

        return Unit.Value;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The content of learning session {Session} is completed.")]
    private static partial void LogContentCompleted(
        ILogger logger,
        Guid session);
}
