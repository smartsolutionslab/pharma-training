using Microsoft.Extensions.Logging;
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
/// <see cref="DueDate.MaximumYearsAhead"/> years ahead refuses it too (400); either saves nothing. A save that lost a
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
public sealed partial class AssignCourseHandler(
    IMemberStore members,
    ICourseVersionStore courses,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<AssignCourseHandler> logger)
    : ICommandHandler<AssignCourse, Result<ComplianceCourseAssignmentDto>>
{
    public async Task<Result<ComplianceCourseAssignmentDto>> HandleAsync(
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();
        Ensure.That(command.Learners).IsNotNull();

        List<PersonIdentifier> learners = [.. command.Learners.Distinct()];
        if (learners.Count == 0) return AssignmentFailures.NoLearners();

        if (learners.Count > AssignCourse.MaximumLearners) return AssignmentFailures.TooManyLearners();

        var access = await ComplianceAccess.RequireAsync(
            members,
            command.By,
            command.Pharmacy,
            Capability.AssignCourses,
            cancellationToken);
        return access switch
        {
            ApiError error => error,
            CurrentMembership => await AssignAsync(command, learners, cancellationToken),
        };
    }

    /// <summary>What the caller may do: assigns the course to the learners who can take it.</summary>
    private async Task<Result<ComplianceCourseAssignmentDto>> AssignAsync(
        AssignCourse command,
        List<PersonIdentifier> learners,
        CancellationToken cancellationToken)
    {
        var now = Timestamp.From(time.GetUtcNow());
        var today = now.DayInGermany();
        if (command.DueDate.AsDate() < today)
        {
            return AssignmentFailures.From(AssignmentErrors.DueDateInThePast(command.DueDate));
        }

        if (command.DueDate.IsTooFarFrom(today))
        {
            return AssignmentFailures.From(AssignmentErrors.DueDateTooFar(command.DueDate));
        }

        if (await courses.FindCourseAsync(command.Course, cancellationToken) is not { } course)
        {
            return AssignmentFailures.CourseNotFound(command.Course);
        }

        if (course.CurrentVersion() is null) return AssignmentFailures.CourseRetired(command.Course);

        var held = await members.HoldMembershipsAsync(command.Pharmacy, learners, cancellationToken);
        if (held is LostRace lostHold) return AssignmentFailures.LostRace(lostHold);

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
                refused.Add(new LearnerRefused(learner, AssignmentFailures.LearnerNotAMember(learner)));
                continue;
            }

            if (alreadyActive.Contains(learner))
            {
                refused.Add(new LearnerRefused(
                    learner,
                    AssignmentFailures.AlreadyActive(AssignmentErrors.AlreadyActive(learner, command.Course))));
                continue;
            }

            var assigning = Assignment.Assign(
                AssignmentIdentifier.New(),
                learner,
                command.Pharmacy,
                command.Course,
                command.DueDate,
                command.Recurrence,
                command.By,
                now);
            switch (assigning)
            {
                case AssignmentError refusal:
                    return AssignmentFailures.From(refusal);
                case Assignment assignment:
                    created.Add(assignment);
                    assigned.Add(new LearnerAssigned(learner, assignment.Id));
                    break;
            }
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
            if (saved is LostRace lostSave) return AssignmentFailures.LostRace(lostSave);

            LogAssigned(
                logger,
                command.Course.Value,
                assigned.Count,
                command.Pharmacy.Value,
                refused.Count);
        }

        return new AssignmentBatch(assigned, refused).ToDto();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Course {Course} is assigned to {Assigned} members of pharmacy {Pharmacy}; {Refused} are refused.")]
    private static partial void LogAssigned(
        ILogger logger,
        Guid course,
        int assigned,
        Guid pharmacy,
        int refused);
}
