using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;

/// <summary>The module's assignments. The module's unit of work saves what is added.</summary>
public sealed class AssignmentStore(ComplianceDbContext context) : IAssignmentStore
{
    /// <summary>An assignment still to be done: open or in progress, the one rule every "active" read here shares.</summary>
    private static readonly Expression<Func<Assignment, bool>> IsActive = assignment =>
        assignment.Status == AssignmentStatus.Open || assignment.Status == AssignmentStatus.InProgress;

    /// <summary>
    /// The columns of an <see cref="AssignmentRecord"/>. It is here rather than beside the record because the completion's
    /// two columns are private to the aggregate (AssignmentConfiguration names them).
    /// </summary>
    private static readonly Expression<Func<Assignment, AssignmentRecord>> ToRecord = assignment => new AssignmentRecord(
        assignment.Id,
        assignment.Learner,
        assignment.Course,
        assignment.AssignedAt,
        assignment.DueDate,
        assignment.Status,
        assignment.TestAccess,
        AssignmentCompletion.Of(
            EF.Property<CertificateId?>(assignment, "Certificate"),
            EF.Property<Timestamp?>(assignment, "CompletedAt")));

    public async Task<Assignment?> ReadAsync(
        AssignmentId assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == assignment, cancellationToken);

    public Task<bool> HasFollowUpAsync(
        AssignmentId assignment,
        CancellationToken cancellationToken) =>
        context.Set<Assignment>().AnyAsync(stored => stored.Follows == assignment, cancellationToken);

    public async Task<IReadOnlyList<AssignmentRecord>> InPharmacyAsync(
        PharmacyId pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .Where(assignment => assignment.Pharmacy == pharmacy)
            .Select(ToRecord)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<PersonId>> ActiveLearnersAsync(
        PharmacyId pharmacy,
        CourseId course,
        IReadOnlyCollection<PersonId> learners,
        CancellationToken cancellationToken)
    {
        Ensure.That(learners).IsNotNull();

        List<PersonId> asked = [.. learners];
        var found = await context.Set<Assignment>()
            .AsNoTracking()
            .Where(assignment => assignment.Pharmacy == pharmacy
                && assignment.Course == course
                && asked.Contains(assignment.Learner))
            .Where(IsActive)
            .Select(assignment => assignment.Learner)
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    public async Task<IReadOnlyList<Assignment>> ActiveOfLearnerAsync(
        PersonId learner,
        CourseId course,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner
                && assignment.Course == course)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public void Add(Assignment assignment) => context.Add(assignment);

    public async Task<IReadOnlyList<Assignment>> ActiveOfLearnerInEveryPharmacyAsync(
        PersonId learner,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public async Task<Assignment?> FindInPharmacyAsync(
        PharmacyId pharmacy,
        AssignmentId assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .FirstOrDefaultAsync(stored => stored.Id == assignment && stored.Pharmacy == pharmacy, cancellationToken);

    public async Task<Assignment?> ReadInPharmacyAsync(
        PharmacyId pharmacy,
        AssignmentId assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == assignment && stored.Pharmacy == pharmacy, cancellationToken);

    public async Task<IReadOnlyList<Assignment>> ActiveOfLearnerInPharmacyAsync(
        PersonId learner,
        PharmacyId pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner
                && assignment.Pharmacy == pharmacy)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AssignmentRecord>> ReadActiveOfLearnerInPharmacyAsync(
        PersonId learner,
        PharmacyId pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .Where(assignment => assignment.Learner == learner
                && assignment.Pharmacy == pharmacy)
            .Where(IsActive)
            .Select(ToRecord)
            .ToListAsync(cancellationToken);
}
