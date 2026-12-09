using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Stores that Organisation ended a membership, once, whether the membership's start has arrived yet or not: the member
/// is kept, and reads as ended whenever it is there. It deduplicates on the membership id, not on
/// <c>Metadata.EventIdentifier</c>: for a fact only ever inserted that is stronger, since it also absorbs a re-publish
/// under a new identifier.
/// <para>
/// It first holds the person in the pharmacy (<see cref="IMemberStore.HoldMembershipsAsync"/>), the hold every use case
/// that opens an assignment of the person there (AssignCourse, a recurring assignment's follow-up) takes before it
/// reads their membership. Unless the person still has another membership in the pharmacy that has not ended (a
/// re-invited person has a new one), it then cancels their open and in-progress assignments there (#30): by the leaving
/// person, the only person the event names, for the reason <see cref="ChangeReason.MembershipEnded"/>, at Compliance's
/// clock. So an assignment committed before the hold is found and cancelled by this sweep, and a use case that waited
/// for the hold reads the ending and refuses the person: none stays open (docs/adr/0064). Completed assignments and
/// those in other pharmacies are never loaded, so never touched. A redelivery sweeps again, which is harmless, but the
/// outcome does not rely on it; what is already cancelled is not loaded again. A hold waited for past its bound throws,
/// so the delivery is tried again. It commits only when it stored or cancelled something, and the hold ends with the
/// transaction, committed or discarded with the delivery's scope. A save that lost a race on an assignment throws, and
/// the retry is idempotent. Nothing is announced to other modules.
/// </para>
/// </summary>
public sealed class MembershipEndedV1Consumer(
    IMemberStore members,
    IAssignmentStore assignments,
    IComplianceUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task HandleAsync(
        MembershipEndedV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.MembershipId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();
        Ensure.That(message.PharmacyId).IsNotEmpty();

        var membership = MembershipId.From(message.MembershipId);
        var person = PersonId.From(message.PersonId);
        var pharmacy = PharmacyId.From(message.PharmacyId);

        var held = await members.HoldMembershipsAsync(pharmacy, [person], cancellationToken);
        if (held.IsFailure)
        {
            throw new InvalidOperationException($"The end of a membership in pharmacy {pharmacy.Value} waited past the lock timeout for the person's hold there (SqlState {SqlState(held.Error)}); the delivery is tried again.");
        }

        var changed = false;
        if (!await members.IsEndedAsync(membership, cancellationToken))
        {
            members.Add(MembershipEnding.Of(membership, person, pharmacy));
            changed = true;
        }

        var others = (await members.ActiveMembershipsAsync(person, pharmacy, cancellationToken))
            .Where(active => active.Membership != membership);
        if (!others.Any())
        {
            var now = Timestamp.From(time.GetUtcNow());
            foreach (var assignment in await assignments.ActiveOfLearnerInPharmacyAsync(
                person,
                pharmacy,
                cancellationToken))
            {
                var cancelled = assignment.Cancel(person, ChangeReason.MembershipEnded, now);
                if (cancelled.IsFailure)
                {
                    throw new UnreachableException($"An active assignment {assignment.Id} was refused cancelling: {cancelled.Error}.");
                }

                changed = true;
            }
        }

        if (changed)
        {
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }

    /// <summary>The SqlState PostgreSQL ended the hold with; a hold never answers a row version that moved on.</summary>
    private static string SqlState(LostRace race) => race switch
    {
        SaveDeadlocked deadlocked => deadlocked.SqlState,
        VersionMovedOn => throw new UnreachableException("A hold answered a row version that moved on."),
    };
}
