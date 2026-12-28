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
            EF.Property<CertificateIdentifier?>(assignment, "Certificate"),
            EF.Property<Timestamp?>(assignment, "CompletedAt")));

    public async Task<Assignment?> ReadAsync(
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == assignment, cancellationToken);

    public Task<bool> HasFollowUpAsync(
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        context.Set<Assignment>().AnyAsync(stored => stored.Follows == assignment, cancellationToken);

    public async Task<IReadOnlyList<AssignmentRecord>> InPharmacyAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .Where(assignment => assignment.Pharmacy == pharmacy)
            .Select(ToRecord)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<PersonIdentifier>> ActiveLearnersAsync(
        PharmacyIdentifier pharmacy,
        CourseIdentifier course,
        IReadOnlyCollection<PersonIdentifier> learners,
        CancellationToken cancellationToken)
    {
        Ensure.That(learners).IsNotNull();

        List<PersonIdentifier> asked = [.. learners];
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
        PersonIdentifier learner,
        CourseIdentifier course,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner
                && assignment.Course == course)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public void Add(Assignment assignment) => context.Add(assignment);

    public async Task<IReadOnlyList<Assignment>> ActiveOfLearnerInEveryPharmacyAsync(
        PersonIdentifier learner,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public async Task<Assignment?> FindInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .FirstOrDefaultAsync(stored => stored.Id == assignment && stored.Pharmacy == pharmacy, cancellationToken);

    public async Task<Assignment?> ReadInPharmacyAsync(
        PharmacyIdentifier pharmacy,
        AssignmentIdentifier assignment,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == assignment && stored.Pharmacy == pharmacy, cancellationToken);

    public async Task<IReadOnlyList<Assignment>> ActiveOfLearnerInPharmacyAsync(
        PersonIdentifier learner,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .Where(assignment => assignment.Learner == learner
                && assignment.Pharmacy == pharmacy)
            .Where(IsActive)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AssignmentRecord>> ReadActiveOfLearnerInPharmacyAsync(
        PersonIdentifier learner,
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        await context.Set<Assignment>()
            .AsNoTracking()
            .Where(assignment => assignment.Learner == learner
                && assignment.Pharmacy == pharmacy)
            .Where(IsActive)
            .Select(ToRecord)
            .ToListAsync(cancellationToken);
}
