using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;

/// <summary>
/// Assigns the course to each learner who is an active member of the pharmacy and has no active assignment of it there,
/// refusing the others by name, and announces each assignment (CourseAssignedV1) in the same commit. The due date is the
/// request's, not a learner's: once the caller may assign, it is checked once against today in Germany, before the
/// course or anyone in the list is looked up. A day in the past refuses the whole request (422, the same rule as
/// <see cref="Assignment.Assign"/>, which keeps its own check), and one more than
/// <see cref="AssignCourse.MaximumYearsAhead"/> years ahead refuses it too (400); either saves nothing. A save that lost a
/// race saves and announces nothing (docs/adr/0002): 409 compliance.assignments-changed when a row moved on, 409
/// compliance.concurrent-save when it deadlocked with another save; one the partial unique index refuses answers 409
/// already-exists.
/// <para>
/// Before it reads who is a member, it holds each learner in the pharmacy, as the end of a membership there does
/// (docs/adr/0065): an ending either committed before and is read, so the learner is refused, or waits until the
/// assignment is saved and then cancels it. A hold waited for past its bound answers 409 compliance.concurrent-save,
/// with nothing saved or announced. The holds end with the commit, or with the request's scope when nothing is created.
/// </para>
/// <para>
/// The answer lists each learner assigned and each refused with the reason. That is a deliberate exception to
/// CQRS-logical's "a command returns at most an identifier": #29 asks for the refusals to be reported per person, and
/// only the command knows them.
/// </para>
/// </summary>
public sealed class AssignCourseHandler(
    IMemberStore members,
    ICourseVersionStore courses,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time)
    : ICommandHandler<AssignCourse, Result<ComplianceCourseAssignmentDto, ApiError>>
{
    public async Task<Result<ComplianceCourseAssignmentDto, ApiError>> HandleAsync(
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();
        Ensure.That(command.Learners).IsNotNull();

        List<PersonId> learners = [.. command.Learners.Distinct()];
        if (learners.Count == 0) return Failure(AssignmentFailures.NoLearners());

        if (learners.Count > AssignCourse.MaximumLearners) return Failure(AssignmentFailures.TooManyLearners());

        var access = await ComplianceAccess.RequireAsync(
            members,
            command.By,
            command.Pharmacy,
            Capability.AssignCourses,
            cancellationToken);
        if (access.IsFailure) return Failure(access.Error);

        var now = Timestamp.From(time.GetUtcNow());
        var today = now.DayInGermany();
        if (command.DueDate.AsDate() < today)
        {
            return Failure(AssignmentFailures.From(AssignmentErrors.DueDateInThePast(command.DueDate)));
        }

        if (command.DueDate.Value > today.Value.AddYears(AssignCourse.MaximumYearsAhead))
        {
            return Failure(AssignmentFailures.DueDateTooFar());
        }

        var course = await courses.FindCourseAsync(command.Course, cancellationToken);
        if (!course.HasValue) return Failure(AssignmentFailures.CourseNotFound(command.Course.Value));

        if (!course.Value.CurrentVersion().HasValue)
        {
            return Failure(AssignmentFailures.CourseRetired(command.Course.Value));
        }

        var held = await members.HoldMembershipsAsync(command.Pharmacy, learners, cancellationToken);
        if (held.IsFailure) return Failure(AssignmentFailures.LostRace(held.Error));

        var activeMembers = await members.ActiveMembersAsync(command.Pharmacy, learners, cancellationToken);
        var alreadyActive = await assignments.ActiveLearnersAsync(
            command.Pharmacy,
            command.Course,
            learners,
            cancellationToken);

        List<Assignment> created = [];
        List<LearnerAssigned> assigned = [];
        List<LearnerRefused> refused = [];
        foreach (var learner in learners)
        {
            if (!activeMembers.Contains(learner))
            {
                refused.Add(new LearnerRefused(learner, AssignmentFailures.LearnerNotAMember(learner.Value)));
                continue;
            }

            if (alreadyActive.Contains(learner))
            {
                refused.Add(new LearnerRefused(
                    learner,
                    AssignmentFailures.AlreadyActive(AssignmentErrors.AlreadyActive(learner, command.Course))));
                continue;
            }

            var assignment = Assignment.Assign(
                AssignmentId.New(),
                learner,
                command.Pharmacy,
                command.Course,
                command.DueDate,
                command.Recurrence,
                command.By,
                now);
            if (assignment.IsFailure) return Failure(AssignmentFailures.From(assignment.Error));

            created.Add(assignment.Value);
            assigned.Add(new LearnerAssigned(learner, assignment.Value.Id));
        }

        if (created.Count > 0)
        {
            foreach (var assignment in created)
            {
                assignments.Add(assignment);
                foreach (var announced in assignment.DomainEvents.OfType<CourseAssigned>())
                {
                    await unitOfWork.PublishAsync(announced.ToIntegrationEvent());
                }
            }

            var saved = await unitOfWork.TryCommitAsync(cancellationToken);
            if (saved.IsFailure) return Failure(AssignmentFailures.LostRace(saved.Error));
        }

        return Success(new AssignmentBatch(assigned, refused).ToDto());
    }
}
