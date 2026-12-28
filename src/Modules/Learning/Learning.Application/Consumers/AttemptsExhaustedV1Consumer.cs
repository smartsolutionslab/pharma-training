using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>
/// Reopens the chapters of the wrong answers when Assessment locks a session's test (ADR 0025). The session notes the
/// announcement's <c>Metadata.EventIdentifier</c> in the same append as the reopen, so the same lock delivered again acts
/// once, even after the learner worked the chapters through anew; a finished session ignores every lock, since a passed
/// test outranks it. Memberships and the version's retirement are not consulted: the outcome concerns an existing
/// session, not a learner's request. A fault throws, so it is retried and then dead-lettered, never dropped: a malformed
/// message, an unknown session, one whose learner, course or version differs, a chapter outside the session, or an
/// append that lost its race, whose retry reloads the stream. Nothing is published: Assessment unlocks on the next
/// <c>ContentCompletedV1</c>.
/// </summary>
public sealed partial class AttemptsExhaustedV1Consumer(
    ILearningAggregateStore sessions,
    ILearningUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<AttemptsExhaustedV1Consumer> logger)
{
    public async Task HandleAsync(
        AttemptsExhaustedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.Metadata).IsNotNull();
        Ensure.That(message.Metadata.EventIdentifier).IsNotEmpty();
        Ensure.That(message.SessionId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();
        Ensure.That(message.FailedChapterIds).IsNotNull();
        Ensure.That(message.FailedChapterIds.Count, nameof(message.FailedChapterIds)).AtLeast(1);
        foreach (var chapter in message.FailedChapterIds)
        {
            Ensure.That(chapter, nameof(message.FailedChapterIds)).IsNotEmpty();
        }

        var session = await TestOutcomeSessions.LoadAsync(sessions, message.ToTestOutcome(), cancellationToken);

        var notice = message.ToExhaustionNotice();
        var reopened = session.ReopenChapters(
            notice,
            message.ToFailedChapters(),
            time.ToTimestamp());
        if (reopened is DomainError refusal)
        {
            var detail = refusal is ChapterNotInCourse notInCourse ? $" Chapter {notInCourse.Chapter} is not in it." : string.Empty;
            throw new InvalidOperationException(
                $"AttemptsExhausted {notice} cannot reopen the chapters of session {message.SessionId}: {refusal.Code}.{detail}");
        }

        if (((IEventSourced)session).PendingEvents.Count > 0)
        {
            // Saving clears the pending events, so what is logged is taken before.
            var reopenings = ((IEventSourced)session).PendingEvents.OfType<ChaptersReopened>().ToList();
            await sessions.SaveAsync(session, cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            foreach (var reopening in reopenings)
            {
                LogReopened(logger, message.SessionId, reopening.Chapters.Count);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Chapters} chapters of learning session {Session} are reopened: the attempts at its test are exhausted.")]
    private static partial void LogReopened(
        ILogger logger,
        Guid session,
        int chapters);
}
