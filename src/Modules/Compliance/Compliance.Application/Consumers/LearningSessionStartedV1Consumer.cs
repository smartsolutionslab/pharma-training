using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Keeps a copy of the session Learning started and puts the learner's open assignments of the course in progress, in
/// every pharmacy. It deduplicates on that copy, not on <c>Metadata.EventIdentifier</c>: a start whose copy Compliance
/// holds changes nothing, whatever its identifier or time, so a second delivery, a replay and the same start announced
/// again by Learning's sweep (#679, docs/adr/0016) leave alone an assignment opened since the first. The first delivery
/// applies the start by when it happened (<c>Metadata.OccurredAt</c>, docs/adr/0023), the copy and the assignments in
/// one commit: a save that lost a race throws and takes the copy back with it, and the retry reloads and applies it
/// again. The copy is kept whether or not the person has an active assignment of the course, and the dashboard tells
/// the running session's version from it (docs/adr/0028); two deliveries at once race on its primary key: the loser
/// throws and its retry finds the copy.
/// </summary>
public sealed class LearningSessionStartedV1Consumer(
    IAssignmentStore assignments,
    ILearnerProgressStore progress,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task HandleAsync(
        LearningSessionStartedV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.SessionId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();

        var session = LearningSessionId.From(message.SessionId);
        if (await progress.HasSessionStartAsync(session, cancellationToken)) return;

        var person = PersonId.From(message.PersonId);
        var course = CourseId.From(message.CourseId);
        // A publisher's clock ahead of Compliance's would otherwise hold off every later lock or unlock: an event
        // stamped in the future counts as having happened when it was received (docs/adr/0023); the copy keeps that too.
        var received = time.GetUtcNow();
        var at = Timestamp.From(message.Metadata.OccurredAt < received ? message.Metadata.OccurredAt : received);
        progress.Add(LearningSessionStart.Of(
            session,
            person,
            course,
            CourseVersionId.From(message.CourseVersionId),
            at));

        foreach (var assignment in await assignments.ActiveOfLearnerAsync(person, course, cancellationToken))
        {
            assignment.MarkStarted(at);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }
}
