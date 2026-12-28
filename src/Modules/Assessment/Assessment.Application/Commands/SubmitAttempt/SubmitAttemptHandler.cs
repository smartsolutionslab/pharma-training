using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.SubmitAttempt;

/// <summary>
/// Scores the open attempt of the learner's own examination on the server against the version's copy; another
/// person's examination is not found, like an unknown one. The examination's events are committed together with what
/// they announce, in the order the stream holds them: a pass is published as TestPassedV1, a failure as TestFailedV1, and the failure of the last
/// allowed attempt also as AttemptsExhaustedV1 with every chapter failed since the last unlock. Every event the submit
/// stores is committed with its marker (#277, #307), so no sweep announces it again (ReannounceTestPasses,
/// ReannounceExhaustions, docs/adr/0016). No sweep reads an AttemptSubmitted any more (#709); its marker is for a
/// replica of an earlier release beside this one, or after a rollback, whose sweep of failures does. A submit that
/// lost the append race answers assessment.examination-changed and stores and publishes nothing; the server does not
/// retry it (docs/adr/0016).
/// </summary>
public sealed partial class SubmitAttemptHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies,
    IAssessmentUnitOfWork unitOfWork,
    IAnnouncedEvents announced,
    TimeProvider time,
    ILogger<SubmitAttemptHandler> logger)
    : ICommandHandler<SubmitAttempt, Result<AttemptIdentifier>>
{
    public async Task<Result<AttemptIdentifier>> HandleAsync(
        SubmitAttempt command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var loaded = await store.LoadAsync<Examination>(command.Examination, cancellationToken);
        if (loaded is not { } examination || examination.Learner != command.Learner)
        {
            return ExaminationFailures.NotFound(command.Examination);
        }

        if (examination.CurrentAttempt is not { } current)
        {
            return ExaminationFailures.From(ExaminationErrors.NoOpenAttempt(examination.Id));
        }

        var attempt = current.Id;

        // An attempt started on the copy, and a copy is never removed: a missing one is a broken store.
        var found = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        if (found is not { } copy)
        {
            throw new InvalidOperationException($"The test definition of course version {examination.CourseVersion} is gone, although examination {examination.Id} started an attempt on it.");
        }

        var now = time.ToTimestamp();
        var submitted = examination.Submit(copy.ToDefinition(), now);
        if (submitted is ExaminationError refusal) return ExaminationFailures.From(refusal);

        // Saving clears the pending events, so what is announced is taken before, and with it the version Marten stores
        // each event at: the examination's version before the save plus its place among the pending events, counted from 1.
        var announcements = AnnouncementsOf(examination);
        var stored = StreamVersionsOf(examination);
        await store.SaveAsync(examination, cancellationToken);

        // Each stored event's marker is committed with the announcements, so no sweep announces any of them again
        // (docs/adr/0016).
        if (announcements.Count > 0)
        {
            foreach (var announcement in announcements)
            {
                await unitOfWork.PublishAsync(announcement);
            }

            foreach (var streamVersion in stored)
            {
                var announcedEvent = new AnnouncedEvent
                {
                    StreamId = command.Examination,
                    StreamVersion = streamVersion,
                    AnnouncedAt = now,
                };
                announced.Add(announcedEvent);
            }
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved is LostRace race) return ExaminationFailures.LostRace(race, command.Examination);

        if (submitted is AttemptOutcome outcome)
        {
            var exhausted = announcements.OfType<AttemptsExhaustedV1>().Any();
            LogSubmitted(
                logger,
                attempt.Value,
                command.Examination.Value,
                outcome,
                exhausted);
        }

        return attempt;
    }

    /// <summary>What the examination's pending events announce to other modules, in the order the stream will hold them.</summary>
    private static List<IntegrationEvent> AnnouncementsOf(Examination examination)
    {
        List<IntegrationEvent> announcements = [];
        foreach (var pending in ((IEventSourced)examination).PendingEvents)
        {
            if (pending is ExaminationPassed passed)
            {
                announcements.Add(passed.ToIntegrationEvent());
            }
            else if (pending is AttemptSubmitted { Outcome: AttemptOutcome.Failed } failed)
            {
                announcements.Add(failed.ToIntegrationEvent(examination));
            }
            else if (pending is ExaminationExhausted exhausted)
            {
                announcements.Add(exhausted.ToIntegrationEvent(examination));
            }
        }

        return announcements;
    }

    /// <summary>
    /// The stream version each pending event will be stored at: a submit stores an AttemptSubmitted and, when it ends the
    /// examination or locks it, an ExaminationPassed or ExaminationExhausted, and its commit announces each of them.
    /// </summary>
    private static List<StreamVersion> StreamVersionsOf(Examination examination)
    {
        var sourced = (IEventSourced)examination;
        return [.. sourced.PendingEvents.Select((_, index) => StreamVersion.From(sourced.Version + index + 1))];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt {Attempt} at examination {Examination} is submitted: {Outcome}; attempts exhausted: {Exhausted}.")]
    private static partial void LogSubmitted(
        ILogger logger,
        Guid attempt,
        Guid examination,
        AttemptOutcome outcome,
        bool exhausted);
}
