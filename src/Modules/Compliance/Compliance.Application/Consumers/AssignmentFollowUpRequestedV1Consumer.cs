using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Creates the follow-up of a completed recurring assignment, from the host's durable local queue, after the completing
/// commit saved the request (docs/adr/0026): same learner, pharmacy, course, recurrence and assigner, due one interval
/// after the completion's day in Germany, and announced as CourseAssignedV1 in the same commit. A retired course still
/// gets its follow-up, so no course store is asked.
/// <para>
/// It deduplicates on the completed assignment, not on <c>Metadata.EventIdentifier</c>: a follow-up records the
/// assignment it follows, so a redelivery finds it and does nothing. Before it reads the learner's membership, it holds
/// the learner in the pharmacy (<see cref="IMemberStore.HoldMembershipsAsync"/>), as an assignment and a membership's
/// end there do (docs/adr/0064): an ending either committed before and is read, or waits until the follow-up is saved
/// and then cancels it. Two deliveries handled at once therefore run one after the other, and the one that waited asks
/// for the follow-up again once it holds the learner, finds the other's and does nothing, as a redelivery does; the
/// unique index stays as the second line (docs/adr/0026). A hold waited for past its bound throws, so the request is
/// tried again; the hold ends with the transaction, committed or discarded with the request's scope. A learner who left
/// the pharmacy, or who already has an active assignment of the course there, gets none, and that is logged. An
/// unknown, one-off or uncompleted assignment is never requested a follow-up, so it throws: the request is retried,
/// then dead-lettered.
/// </para>
/// </summary>
public sealed partial class AssignmentFollowUpRequestedV1Consumer(
    IAssignmentStore assignments,
    IMemberStore members,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<AssignmentFollowUpRequestedV1Consumer> logger)
{
    public async Task HandleAsync(
        AssignmentFollowUpRequestedV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.AssignmentId).IsNotEmpty();

        var id = AssignmentId.From(message.AssignmentId);
        var found = await assignments.ReadAsync(id, cancellationToken);
        if (!found.HasValue)
        {
            throw new InvalidOperationException($"Assignment {id} was requested a follow-up but is not stored.");
        }

        if (await assignments.HasFollowUpAsync(id, cancellationToken)) return;

        var completed = found.Value;
        var held = await members.HoldMembershipsAsync(completed.Pharmacy, [completed.Learner], cancellationToken);
        if (held.IsFailure)
        {
            throw new InvalidOperationException($"The follow-up of assignment {id} waited past the lock timeout for its learner's hold in pharmacy {completed.Pharmacy.Value} (SqlState {SqlState(held.Error)}); the request is tried again.");
        }

        // Another delivery of the request that held the learner first saved the follow-up while this one waited.
        if (await assignments.HasFollowUpAsync(id, cancellationToken)) return;

        var activeMembers = await members.ActiveMembersAsync(
            completed.Pharmacy,
            [completed.Learner],
            cancellationToken);
        if (!activeMembers.Contains(completed.Learner))
        {
            LogLearnerLeft(logger, id.Value, completed.Pharmacy.Value);
            return;
        }

        var alreadyActive = await assignments.ActiveLearnersAsync(
            completed.Pharmacy,
            completed.Course,
            [completed.Learner],
            cancellationToken);
        if (alreadyActive.Contains(completed.Learner))
        {
            LogAlreadyActive(logger, id.Value);
            return;
        }

        var followUp = completed.FollowUp(AssignmentId.New(), Timestamp.From(time.GetUtcNow()));
        if (!followUp.HasValue)
        {
            throw new InvalidOperationException($"Assignment {id} was requested a follow-up but is {completed.Status}, recurring: {completed.Recurrence is not null}.");
        }

        var next = followUp.Value;
        assignments.Add(next);
        foreach (var assigned in next.DomainEvents.OfType<CourseAssigned>())
        {
            await unitOfWork.PublishAsync(assigned.ToIntegrationEvent());
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>The SqlState PostgreSQL ended the hold with; a hold never answers a row version that moved on.</summary>
    private static string SqlState(LostRace race) => race switch
    {
        SaveDeadlocked deadlocked => deadlocked.SqlState,
        VersionMovedOn => throw new UnreachableException("A hold answered a row version that moved on."),
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "No follow-up of assignment {Assignment}: the learner is no longer a member of pharmacy {Pharmacy}.")]
    private static partial void LogLearnerLeft(
        ILogger logger,
        Guid assignment,
        Guid pharmacy);

    [LoggerMessage(Level = LogLevel.Information, Message = "No follow-up of assignment {Assignment}: the learner has an active assignment of the course in the pharmacy.")]
    private static partial void LogAlreadyActive(
        ILogger logger,
        Guid assignment);
}
