using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Locks or unlocks the test of every active assignment of the learner's course, in every pharmacy, at the time the event
/// counts as having happened (<see cref="EventTimeMappings"/>), and commits. Without an active assignment nothing is saved.
/// </summary>
public static class LearnerTestLock
{
    public static async Task ApplyAsync(
        IAssignmentStore assignments,
        IComplianceUnitOfWork unitOfWork,
        TimeProvider time,
        IntegrationEvent message,
        PersonIdentifier learner,
        CourseIdentifier course,
        Action<Assignment, Timestamp> step,
        CancellationToken cancellationToken)
    {
        Ensure.That(assignments).IsNotNull();
        Ensure.That(unitOfWork).IsNotNull();
        Ensure.That(step).IsNotNull();

        var active = await assignments.ActiveOfLearnerAsync(learner, course, cancellationToken);
        if (active.Count == 0) return;

        var at = message.ToTimestampNoLaterThanNow(time);
        foreach (var assignment in active)
        {
            step(assignment, at);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }
}
