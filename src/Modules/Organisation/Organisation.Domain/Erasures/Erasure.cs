using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>
/// The erasure log's entry for one request: who of the support staff asked and when, what became of the confirmation
/// mail, and which modules have completed their part. It holds the erased person's id only while the erasure is pending
/// (its confirmation not handled yet), so a second request for them finds it (#514); handling the confirmation forgets
/// it. It never holds the person's name or address.
/// </summary>
public sealed class Erasure : AggregateRoot<ErasureId>
{
    private readonly List<ErasureStep> steps = [];

    private Erasure(ErasureId id, PersonId person, PersonId requestedBy, Timestamp requestedAt)
        : base(id)
    {
        Person = person;
        RequestedBy = requestedBy;
        RequestedAt = requestedAt;
    }

    public PersonId RequestedBy { get; }

    public Timestamp RequestedAt { get; }

    public ErasureConfirmation Confirmation { get; private set; } = ErasureConfirmation.Pending;

    public Timestamp? ConfirmationHandledAt { get; private set; }

    /// <summary>The person whose erasure this is, while it is pending; none once its confirmation is handled.</summary>
    public PersonId? Person { get; private set; }

    public IReadOnlyList<ErasureStep> Steps => steps;

    /// <summary>Logs the person's erasure, pending until its confirmation is handled; it holds the person until then.</summary>
    public static Erasure Request(ErasureId id, PersonId person, PersonId requestedBy, Timestamp now)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(person).IsNotNull();
        Ensure.That(requestedBy).IsNotNull();
        Ensure.That(now).IsNotNull();
        return new Erasure(id, person, requestedBy, now);
    }

    /// <summary>
    /// Records what became of the confirmation mail and forgets the person; one that is handled already stays as it was.
    /// </summary>
    public void ConfirmationHandled(ErasureConfirmation confirmation, Timestamp now)
    {
        Ensure.That((int)confirmation, nameof(confirmation)).Satisfies(value => value != (int)ErasureConfirmation.Pending, "A handled confirmation is mailed, refused or had no address.");
        Ensure.That(now).IsNotNull();

        if (Confirmation != ErasureConfirmation.Pending)
        {
            return;
        }

        Confirmation = confirmation;
        ConfirmationHandledAt = now;
        Person = null;
    }

    /// <summary>Whether the module's part is recorded as done.</summary>
    public bool HasCompleted(ErasureModule module)
    {
        Ensure.That(module).IsNotNull();
        return steps.Any(step => step.Module == module);
    }

    /// <summary>Records the module's part as done; a step that is recorded already stays as it was.</summary>
    public void CompleteStep(ErasureModule module, Timestamp now)
    {
        Ensure.That(module).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (HasCompleted(module))
        {
            return;
        }

        steps.Add(ErasureStep.Completed(module, now));
    }
}
