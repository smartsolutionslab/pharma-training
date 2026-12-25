using System.Data;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;

/// <summary>
/// The course versions with their chapters and questions, and the records of their returns. The module's unit of work
/// saves what is added or changed.
/// </summary>
public sealed class CourseVersionStore(EditorialDbContext context) : ICourseVersionStore
{
    public void Add(CourseVersion version) => context.Add(version);

    public void AddReturn(CourseVersionReturn record) => context.Add(record);

    public async Task<Option<PagedResult<CourseVersionReturn>>> ListReturnsAsync(
        CourseVersionId version,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        if (!await context.Set<CourseVersion>().AnyAsync(stored => stored.Id == version, cancellationToken))
        {
            return Option<PagedResult<CourseVersionReturn>>.None;
        }

        var returns = context.Set<CourseVersionReturn>().AsNoTracking().Where(record => record.Version == version);
        var total = await returns.CountAsync(cancellationToken);
        var items = await returns
            .OrderByDescending(record => record.ReturnedAt)
            .ThenByDescending(record => record.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .ToListAsync(cancellationToken);
        var pagedResult = new PagedResult<CourseVersionReturn>(
            items,
            total,
            page.Value,
            pageSize.Value);
        return Option<PagedResult<CourseVersionReturn>>.Some(pagedResult);
    }

    /// <summary>
    /// The version as it is read back, untracked, loaded in one snapshot by <see cref="FindInOneSnapshotAsync"/>.
    /// </summary>
    public Task<Option<CourseVersion>> FindAsync(
        CourseVersionId id,
        CancellationToken cancellationToken) =>
        FindInOneSnapshotAsync(WithContent().AsNoTracking(), id, cancellationToken);

    /// <summary>
    /// The version to change, tracked, loaded in one snapshot by <see cref="FindInOneSnapshotAsync"/>, so a chapter or
    /// question another editor adds between its split queries cannot break the load. The snapshot is committed before
    /// the save, which the unit of work runs in a transaction of its own; the row version read in the snapshot still
    /// guards that save, so the loser of a race is told the version changed.
    /// </summary>
    public Task<Option<CourseVersion>> FindForUpdateAsync(
        CourseVersionId id,
        CancellationToken cancellationToken) =>
        FindInOneSnapshotAsync(WithContent(), id, cancellationToken);

    public async Task<Option<CourseVersionId>> FindByNumberAsync(
        CourseId course,
        VersionNumber number,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Where(version => version.Course == course && version.Number == number)
            .Select(version => version.Id)
            .SingleOrDefaultAsync(cancellationToken) is { } stored
            ? Option<CourseVersionId>.Some(stored)
            : Option<CourseVersionId>.None;

    public async Task<PagedResult<CourseVersion>> ListAsync(
        CourseVersionStatus? status,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var versions = context.Set<CourseVersion>().AsNoTracking();
        if (status is { } wanted)
        {
            versions = versions.Where(version => version.Status == wanted);
        }

        var total = await versions.CountAsync(cancellationToken);
        var items = await versions
            .OrderBy(version => version.Title)
            .ThenByDescending(version => version.Number)
            .ThenBy(version => version.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .ToListAsync(cancellationToken);
        return new PagedResult<CourseVersion>(items, total, page.Value, pageSize.Value);
    }

    /// <summary>
    /// Tracked and without their content: superseding changes only the version itself, and the row version loaded
    /// with it makes a save that lost a race to another change of it fail.
    /// </summary>
    public async Task<IReadOnlyList<CourseVersion>> ListPublishedForUpdateAsync(
        CourseId course,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Untracked, with the chapters in order: the passages to index are cut from them. Publishing supersedes the course's
    /// other published versions in the same save, so there is one; the newest is taken should there ever be more.
    /// </summary>
    public async Task<Option<CourseVersion>> FindPublishedOfCourseAsync(
        CourseId course,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Include(version => version.Chapters.OrderBy(chapter => EF.Property<int>(
                chapter,
                ChapterConfiguration.Position)))
            .Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)
            .OrderByDescending(version => version.Number)
            .FirstOrDefaultAsync(cancellationToken) is { } published
            ? Option<CourseVersion>.Some(published)
            : Option<CourseVersion>.None;

    public async Task<IReadOnlyList<CourseVersionId>> ListAnnouncedAsync(CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Where(version => version.PublishedAt != null || version.RetiredAt != null)
            .OrderBy(version => version.Course)
            .ThenBy(version => version.Number)
            .Select(version => version.Id)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Runs the version's split queries in one REPEATABLE READ transaction, committed right after the load, so they read
    /// one snapshot: a change committed between them (a chapter added or removed, a question's options replaced) shows
    /// in none of them or in all, never in some, which EF Core would refuse with a concurrency exception.
    /// </summary>
    private Task<Option<CourseVersion>> FindInOneSnapshotAsync(
        IQueryable<CourseVersion> versions,
        CourseVersionId id,
        CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            async cancellation =>
            {
                await using var snapshot = await context.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    cancellation);
                var found = await versions.SingleOrDefaultAsync(
                    version => version.Id == id,
                    cancellation) is { } version
                    ? Option<CourseVersion>.Some(version)
                    : Option<CourseVersion>.None;
                await snapshot.CommitAsync(cancellation);
                return found;
            },
            cancellationToken);

    /// <summary>
    /// The version with its chapters, its questions and their options, each in its order. Split into one query per
    /// collection, so the chapters are not repeated for every question and option.
    /// </summary>
    private IQueryable<CourseVersion> WithContent() =>
        context.Set<CourseVersion>()
            .Include(version => version.Chapters.OrderBy(chapter => EF.Property<int>(
                chapter,
                ChapterConfiguration.Position)))
            .Include(version => version.Questions.OrderBy(question => EF.Property<int>(
                question,
                QuestionConfiguration.Position)))
            .ThenInclude(question => question.Options.OrderBy(option => EF.Property<int>(
                option,
                AnswerOptionConfiguration.Position)))
            .AsSplitQuery();
}
