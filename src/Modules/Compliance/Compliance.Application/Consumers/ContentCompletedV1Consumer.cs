using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Unlocks the test of the learner's active assignments of the course when Learning saw the content worked through (again), in every pharmacy.
/// It does not deduplicate on <c>Metadata.EventIdentifier</c>: the assignment applies the event by when it happened
/// (<c>Metadata.OccurredAt</c>, docs/adr/0023), so a second delivery, a replay and a reordering change nothing by
/// themselves, which is stronger, since it also absorbs an old event under a new identifier. A save that lost a race
/// throws, and the retry reloads and applies it again.
/// </summary>
public sealed class ContentCompletedV1Consumer(
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task HandleAsync(
        ContentCompletedV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.SessionId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();

        await LearnerTestLock.ApplyAsync(
            assignments,
            unitOfWork,
            time,
            message,
            PersonId.From(message.PersonId),
            CourseId.From(message.CourseId),
            (assignment, at) => assignment.Unlock(at),
            cancellationToken);
    }
}
