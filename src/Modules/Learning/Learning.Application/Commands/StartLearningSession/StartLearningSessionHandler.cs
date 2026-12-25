using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.StartLearningSession;

/// <summary>
/// Only an active member of any pharmacy may start or resume a session (docs/adr/0017); the membership is checked
/// before the version is looked up, so a non-member cannot tell which versions Learning holds. At most one unfinished
/// session per learner and course version: a run not finished yet is resumed, and otherwise the next run starts with the
/// chapters of Learning's copy of the version. The new run's id is derived from learner, version and run, so of two
/// concurrent first starts the second stream is refused by the store (409 already-exists).
/// A retired version starts no new run; a run not finished yet is still resumed. A start that read the version as not
/// retired just before its retirement was stored still starts: that session began before the retirement, and no lock
/// is taken against it.
/// A created session is committed together with its LearningSessionStartedV1 and the marker of its stored SessionStarted
/// (the session's own stream, version 1; #679, docs/adr/0016), so the module's announcement sweep of starts
/// (ReannounceSessionStarts) never announces it again. A resume announces nothing, and the losing concurrent start's
/// commit is refused with its announcement.
/// </summary>
public sealed class StartLearningSessionHandler(
    ICourseVersionCopies versions,
    IMembershipCopies memberships,
    ILearningSessions sessions,
    ILearningAggregateStore store,
    ILearningUnitOfWork unitOfWork,
    IAnnouncedEvents announced,
    TimeProvider time)
    : ICommandHandler<StartLearningSession, Result<LearningSessionStart, ApiError>>
{
    public async Task<Result<LearningSessionStart, ApiError>> HandleAsync(
        StartLearningSession command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var access = await LearnerAccess.RequireActiveMemberAsync(memberships, command.Learner, cancellationToken);
        if (access.IsFailure) return Failure(access.Error);

        var copy = await versions.FindAsync(command.Version, cancellationToken);
        if (!copy.HasValue) return Failure(LearningSessionFailures.CourseVersionNotFound(command.Version.Value));

        var runs = await sessions.ListAsync(command.Learner, command.Version, cancellationToken);
        var unfinished = runs
            .Where(run => run.Status != SessionStatus.Finished)
            .OrderByDescending(run => run.StartedAt)
            .FirstOrDefault();
        if (unfinished is not null) return Success(new LearningSessionStart(unfinished.Id, Created: false));

        if (await versions.IsRetiredAsync(command.Version, cancellationToken))
        {
            return Failure(LearningSessionFailures.CourseVersionRetired(command.Version.Value));
        }

        var now = time.GetUtcNow();
        var session = Start(command, copy.Value, SessionRun.From(runs.Count + 1), now);

        // Saving clears the pending events, so the start is taken before, with the version Marten stores it at: the
        // session's version before the save plus its place among the pending events, counted from 1.
        var sourced = (IEventSourced)session;
        var (started, streamVersion) = sourced.PendingEvents
            .Select((pendingEvent, index) => (Event: pendingEvent, StreamVersion: sourced.Version + index + 1))
            .Where(pending => pending.Event is SessionStarted)
            .Select(pending => ((SessionStarted)pending.Event, pending.StreamVersion))
            .Single();
        await store.SaveAsync(session, cancellationToken);

        // The announcement and its marker are committed with the start itself, so a sweep never announces it again.
        await unitOfWork.PublishAsync(started.ToIntegrationEvent());
        announced.Add(new AnnouncedEvent { StreamId = session.Id.Value, StreamVersion = streamVersion, AnnouncedAt = now });
        await unitOfWork.CommitAsync(cancellationToken);
        return Success(new LearningSessionStart(session.Id.Value, Created: true));
    }

    private static LearningSession Start(
        StartLearningSession command,
        CourseVersionCopy version,
        SessionRun run,
        DateTimeOffset now)
    {
        var chapters = version.Chapters.OrderBy(chapter => chapter.Position).ToList();
        return LearningSession.Start(
            LearningSessionId.For(command.Learner, command.Version, run),
            command.Learner,
            CourseId.From(version.CourseId),
            command.Version,
            ChaptersOf(chapters, ChapterKind.Text),
            ChaptersOf(chapters, ChapterKind.Pdf),
            ChaptersOf(chapters, ChapterKind.Video),
            Timestamp.From(now));
    }

    private static List<ChapterId> ChaptersOf(
        IEnumerable<CourseVersionChapterCopy> chapters,
        ChapterKind kind) =>
        [.. chapters.Where(chapter => chapter.Kind == kind).Select(chapter => ChapterId.From(chapter.ChapterId))];
}
