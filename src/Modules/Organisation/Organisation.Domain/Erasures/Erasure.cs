using System.Diagnostics;
using System.Runtime.CompilerServices;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>
/// The erasure log's entry for one request: who of the support staff asked and when, what became of the confirmation
/// mail, and which modules have completed their part. It holds the erased person's id while the erasure is pending, from
/// the request until the step <c>keycloak</c> deletes their account: a second request for them finds it (#514), and the
/// person may neither accept an invitation nor register a pharmacy while their account can still sign in (#539, owner
/// decision (a)). Completing that step forgets it. It never holds the person's name or address.
/// </summary>
public sealed class Erasure : AggregateRoot<ErasureIdentifier>
{
    private readonly List<ErasureStep> steps = [];

    private Erasure(
        ErasureIdentifier id,
        PersonIdentifier person,
        PersonIdentifier requestedBy,
        Timestamp requestedAt)
        : base(id)
    {
        State = new PendingErasure(person);
        RequestedBy = requestedBy;
        RequestedAt = requestedAt;
    }

    public PersonIdentifier RequestedBy { get; }

    public Timestamp RequestedAt { get; }

    /// <summary>
    /// The person while the erasure is pending, read from its row and written back to it; none once the step
    /// <c>keycloak</c> is completed.
    /// </summary>
    public ErasureState State
    {
        get => Person is { } person ? new PendingErasure(person) : new CompletedErasure();

        private set => Person = value switch
        {
            PendingErasure pending => pending.Person,
            CompletedErasure => null,
        };
    }

    /// <summary>
    /// What became of the confirmation mail, read from its row and written back to it. A handled row without the instant
    /// it was handled is one the Domain never writes, and reading its state throws.
    /// </summary>
    public ErasureConfirmationState ConfirmationState
    {
        get => Confirmation == ErasureConfirmation.Pending
            ? new PendingConfirmation()
            : new HandledConfirmation(Confirmation, Stored(ConfirmationHandledAt));

        private set => (Confirmation, ConfirmationHandledAt) = value switch
        {
            PendingConfirmation => (ErasureConfirmation.Pending, (Timestamp?)null),
            HandledConfirmation handled => (handled.Outcome, handled.HandledAt),
        };
    }

    public IReadOnlyList<ErasureStep> Steps => steps;

    // The states' columns, which EF Core reads and writes by these names (ErasureConfiguration); everyone else reads
    // State and ConfirmationState.
    private ErasureConfirmation Confirmation { get; set; } = ErasureConfirmation.Pending;

    private Timestamp? ConfirmationHandledAt { get; set; }

    private PersonIdentifier? Person { get; set; }

    /// <summary>Logs the person's erasure, pending until the step <c>keycloak</c> completes; it holds the person until then.</summary>
    public static Erasure Request(
        ErasureIdentifier id,
        PersonIdentifier person,
        PersonIdentifier requestedBy,
        Timestamp now)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(person).IsNotNull();
        Ensure.That(requestedBy).IsNotNull();
        Ensure.That(now).IsNotNull();
        return new Erasure(id, person, requestedBy, now);
    }

    /// <summary>
    /// Records what became of the confirmation mail; one that is handled already stays as it was. The person stays held
    /// until the step <c>keycloak</c> (#539).
    /// </summary>
    public void ConfirmationHandled(
        ErasureConfirmation confirmation,
        Timestamp now)
    {
        Ensure.That((int)confirmation, nameof(confirmation)).Satisfies(
            value => value != (int)ErasureConfirmation.Pending,
            "A handled confirmation is mailed, refused or had no address.");
        Ensure.That(now).IsNotNull();

        if (Confirmation != ErasureConfirmation.Pending) return;

        ConfirmationState = new HandledConfirmation(confirmation, now);
    }

    /// <summary>Whether the module's part is recorded as done.</summary>
    public bool HasCompleted(ErasureModule module)
    {
        Ensure.That(module).IsNotNull();
        return steps.Any(step => step.Module == module);
    }

    /// <summary>
    /// Records the module's part as done; a step that is recorded already stays as it was. The step <c>keycloak</c>, the
    /// account's deletion and the erasure's last hold on the person, forgets the person (#539).
    /// </summary>
    public void CompleteStep(
        ErasureModule module,
        Timestamp now)
    {
        Ensure.That(module).IsNotNull();
        Ensure.That(now).IsNotNull();

        if (HasCompleted(module)) return;

        steps.Add(ErasureStep.Completed(module, now));
        if (module == ErasureModule.Keycloak)
        {
            State = new CompletedErasure();
        }
    }

    private T Stored<T>(
        T? value,
        [CallerArgumentExpression(nameof(value))] string column = "")
        where T : class =>
        value ?? throw new UnreachableException($"Erasure {Id.Value} is {Confirmation} but holds no {column}.");
}
