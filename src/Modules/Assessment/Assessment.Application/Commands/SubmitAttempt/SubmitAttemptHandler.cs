using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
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
public sealed class SubmitAttemptHandler(
    IAssessmentAggregateStore store,
    ITestDefinitionCopies copies,
    IAssessmentUnitOfWork unitOfWork,
    IAnnouncedEvents announced,
    TimeProvider time)
    : ICommandHandler<SubmitAttempt, Result<AttemptId, ApiError>>
{
    public async Task<Result<AttemptId, ApiError>> HandleAsync(
        SubmitAttempt command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var loaded = await store.LoadAsync<Examination>(command.Examination, cancellationToken);
        if (!loaded.HasValue || loaded.Value.Learner != command.Learner)
        {
            return Failure(ExaminationFailures.NotFound(command.Examination.Value));
        }

        var examination = loaded.Value;
        if (!examination.CurrentAttempt.HasValue)
        {
            return Failure(ExaminationFailures.From(ExaminationErrors.NoOpenAttempt(examination.Id)));
        }

        var attempt = examination.CurrentAttempt.Value.Id;

        // An attempt started on the copy, and a copy is never removed: a missing one is a broken store.
        var copy = await copies.FindAsync(examination.CourseVersion, cancellationToken);
        if (!copy.HasValue)
        {
            throw new InvalidOperationException($"The test definition of course version {examination.CourseVersion} is gone, although examination {examination.Id} started an attempt on it.");
        }

        var now = time.GetUtcNow();
        var submitted = examination.Submit(copy.Value.ToDefinition(), Timestamp.From(now));
        if (submitted.IsFailure) return Failure(ExaminationFailures.From(submitted.Error));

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
                announced.Add(new AnnouncedEvent { StreamId = command.Examination.Value, StreamVersion = streamVersion, AnnouncedAt = now });
            }
        }

        var saved = await unitOfWork.TryCommitAsync(cancellationToken);
        if (saved.IsFailure) return Failure(ExaminationFailures.LostRace(saved.Error, command.Examination.Value));

        return Success(attempt);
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
    private static List<long> StreamVersionsOf(Examination examination)
    {
        var sourced = (IEventSourced)examination;
        return [.. sourced.PendingEvents.Select((_, index) => sourced.Version + index + 1)];
    }
}
