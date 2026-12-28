using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>
/// The assignments table in memory, and the module's unit of work over it: what is added is stored, and what is
/// published is sent, only once committed. An assignment is active while it is open or in progress, as the partial
/// unique index counts it. <see cref="LoseNextCommit"/> makes the next <see cref="TryCommitAsync"/> lose a race, as a
/// save does that deadlocked with another or whose rows another save changed. Its reads of active learners are recorded in
/// <see cref="Calls"/>, a list it may share with the member store's call log, so a test sees the order of both.
/// </summary>
internal sealed class InMemoryAssignmentStore(List<string>? calls = null) : IAssignmentStore, IComplianceUnitOfWork
{
    private readonly List<Assignment> added = [];
    private readonly List<IntegrationEvent> queued = [];
    private bool loseNextCommit;

    private LostRace how = new VersionMovedOn();

    public List<Assignment> Stored { get; } = [];

    public List<IntegrationEvent> Published { get; } = [];

    public int Commits { get; private set; }

    /// <summary>What was asked of the assignments, in order: the read <c>active-learners</c>.</summary>
    public List<string> Calls { get; } = calls ?? [];

    public Task<Assignment?> ReadAsync(
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(Stored.FirstOrDefault(stored => stored.Id == assignment));
    }

    public Task<bool> HasFollowUpAsync(
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.Any(stored => stored.Follows == assignment));

    public Task<IReadOnlyList<AssignmentRecord>> InPharmacyAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AssignmentRecord> inPharmacy =
        [
            .. Stored.Where(assignment => assignment.Pharmacy == pharmacy).Select(Record),
        ];
        return Task.FromResult(inPharmacy);
    }

    public Task<IReadOnlySet<PersonIdentifier>> ActiveLearnersAsync(
        PharmacyIdentifier pharmacy,
        CourseIdentifier course,
        IReadOnlyCollection<PersonIdentifier> learners,
        CancellationToken cancellationToken)
    {
        Calls.Add("active-learners");
        IReadOnlySet<PersonIdentifier> active = Stored
            .Where(assignment => assignment.Pharmacy == pharmacy
                && assignment.Course == course
                && learners.Contains(assignment.Learner)
                && assignment.Status is AssignmentStatus.Open or AssignmentStatus.InProgress)
            .Select(assignment => assignment.Learner)
            .ToHashSet();
        return Task.FromResult(active);
    }

    public Task<IReadOnlyList<Assignment>> ActiveOfLearnerAsync(
        PersonIdentifier learner,
        CourseIdentifier course,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Assignment> active = Stored
            .Where(assignment => assignment.Learner == learner
                && assignment.Course == course
                && assignment.Status is AssignmentStatus.Open or AssignmentStatus.InProgress)
            .ToList();
        return Task.FromResult(active);
    }

    public void Add(Assignment assignment) => added.Add(assignment);

    /// <summary>The stored instances themselves, so what the caller changes is "tracked" and stays changed.</summary>
    public Task<IReadOnlyList<Assignment>> ActiveOfLearnerInEveryPharmacyAsync(
        PersonIdentifier learner,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Assignment> active =
        [
            .. Stored.Where(assignment => assignment.Learner == learner
                && assignment.Status is AssignmentStatus.Open or AssignmentStatus.InProgress),
        ];
        return Task.FromResult(active);
    }

    /// <summary>The stored instance itself, so what the caller changes is "tracked" and stays changed.</summary>
    public Task<Assignment?> FindInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        Task.FromResult(InPharmacy(pharmacy, assignment));

    public Task<Assignment?> ReadInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        Task.FromResult(InPharmacy(pharmacy, assignment));

    /// <summary>How often a tracked read of a learner's active assignments in a pharmacy was asked for; a query asks for none.</summary>
    public int TrackedReadsOfLearnerInPharmacy { get; private set; }

    public Task<IReadOnlyList<AssignmentRecord>> ReadActiveOfLearnerInPharmacyAsync(
        PersonIdentifier learner,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AssignmentRecord> active =
        [
            .. Stored
                .Where(assignment => assignment.Learner == learner
                    && assignment.Pharmacy == pharmacy
                    && assignment.Status is AssignmentStatus.Open or AssignmentStatus.InProgress)
                .Select(Record),
        ];
        return Task.FromResult(active);
    }

    public Task<IReadOnlyList<Assignment>> ActiveOfLearnerInPharmacyAsync(
        PersonIdentifier learner,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken)
    {
        TrackedReadsOfLearnerInPharmacy++;
        IReadOnlyList<Assignment> active =
        [
            .. Stored.Where(assignment => assignment.Learner == learner
                && assignment.Pharmacy == pharmacy
                && assignment.Status is AssignmentStatus.Open or AssignmentStatus.InProgress),
        ];
        return Task.FromResult(active);
    }

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        queued.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Stored.AddRange(added);
        added.Clear();
        Published.AddRange(queued);
        queued.Clear();
        Commits++;
        return Task.CompletedTask;
    }

    /// <summary>
    /// The next <see cref="TryCommitAsync"/> loses a race, as a version that moved on unless <paramref name="how"/>
    /// says otherwise, and stores and sends nothing.
    /// </summary>
    public void LoseNextCommit(LostRace? how = null)
    {
        loseNextCommit = true;
        this.how = how ?? new VersionMovedOn();
    }

    public async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        if (loseNextCommit)
        {
            loseNextCommit = false;
            added.Clear();
            queued.Clear();
            return how;
        }

        await CommitAsync(cancellationToken);
        return Unit.Value;
    }

    private static AssignmentRecord Record(Assignment assignment) =>
        new(
            assignment.Id,
            assignment.Learner,
            assignment.Course,
            assignment.AssignedAt,
            assignment.DueDate,
            assignment.Status,
            assignment.TestAccess,
            assignment.Completion);

    private Assignment? InPharmacy(
        PharmacyIdentifier pharmacy,
        AssignmentIdentifier id)
    {
        return Stored.FirstOrDefault(assignment => assignment.Id == id && assignment.Pharmacy == pharmacy);
    }
}
