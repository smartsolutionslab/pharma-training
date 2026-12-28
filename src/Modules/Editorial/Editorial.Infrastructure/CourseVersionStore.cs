using System.Data;
using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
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

    public async Task<PagedResult<EditorialCourseVersionReturnDto>?> ListReturnsAsync(
        CourseVersionIdentifier version,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        if (!await context.Set<CourseVersion>().AnyAsync(stored => stored.Id == version, cancellationToken))
        {
            return null;
        }

        var returns = context.Set<CourseVersionReturn>().AsNoTracking().Where(record => record.Version == version);
        var total = await returns.CountAsync(cancellationToken);
        var items = await returns
            .OrderByDescending(record => record.ReturnedAt)
            .ThenByDescending(record => record.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(CourseVersionReturnMappings.ToDtoExpression())
            .ToListAsync(cancellationToken);
        var pagedResult = new PagedResult<EditorialCourseVersionReturnDto>(
            items,
            total,
            page.Value,
            pageSize.Value);
        return pagedResult;
    }

    /// <summary>
    /// Untracked and in one snapshot, like <see cref="FindAsync"/>, but as the DTO: a chapter's extracted text, up to
    /// 200,000 characters, is not read. Every save numbers the stored positions from 1 without a gap
    /// (<see cref="EditorialDbContext"/>), so they are the places the DTO answers.
    /// </summary>
    public Task<CourseVersionWithThumbnail?> FindDtoAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken)
    {
        var toDto = CourseVersionMappings.ToDtoExpression(
            chapter => EF.Property<int>(chapter, ChapterConfiguration.Position),
            question => EF.Property<int>(question, QuestionConfiguration.Position),
            option => EF.Property<int>(option, AnswerOptionConfiguration.Position));
        Expression<Func<CourseVersion, CourseVersionWithThumbnail>> withThumbnail = version =>
            new CourseVersionWithThumbnail(toDto.Compile()(version), version.Thumbnail);
        var versions = context.Set<CourseVersion>()
            .AsNoTracking()
            .AsSplitQuery()
            .Where(version => version.Id == id)
            .Select(withThumbnail.Splice());
        return FindInOneSnapshotAsync(versions, cancellationToken);
    }

    public Task<CourseVersion?> FindWithoutContentAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersion>()
            .AsNoTracking()
            .SingleOrDefaultAsync(version => version.Id == id, cancellationToken);

    /// <summary>
    /// The version as it is read back, untracked, loaded in one snapshot by <see cref="FindInOneSnapshotAsync"/>.
    /// </summary>
    public Task<CourseVersion?> FindAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken) =>
        FindInOneSnapshotAsync(WithContent(id).AsNoTracking(), cancellationToken);

    /// <summary>
    /// The version to change, tracked, loaded in one snapshot by <see cref="FindInOneSnapshotAsync"/>, so a chapter or
    /// question another editor adds between its split queries cannot break the load. The snapshot is committed before
    /// the save, which the unit of work runs in a transaction of its own; the row version read in the snapshot still
    /// guards that save, so the loser of a race is told the version changed.
    /// </summary>
    public Task<CourseVersion?> FindForUpdateAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken) =>
        FindInOneSnapshotAsync(WithContent(id), cancellationToken);

    public async Task<CourseVersionIdentifier?> FindByNumberAsync(
        CourseIdentifier course,
        VersionNumber number,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Where(version => version.Course == course && version.Number == number)
            .Select(version => version.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<EditorialCourseVersionSummaryDto>> ListAsync(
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
            .Select(CourseVersionMappings.ToSummaryDtoExpression())
            .ToListAsync(cancellationToken);
        return new PagedResult<EditorialCourseVersionSummaryDto>(items, total, page.Value, pageSize.Value);
    }

    /// <summary>
    /// Tracked and without their content: superseding changes only the version itself, and the row version loaded
    /// with it makes a save that lost a race to another change of it fail.
    /// </summary>
    public async Task<IReadOnlyList<CourseVersion>> ListPublishedForUpdateAsync(
        CourseIdentifier course,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Untracked, with the chapters in order: the passages to index are cut from them. Publishing supersedes the course's
    /// other published versions in the same save, so there is one; the newest is taken should there ever be more.
    /// </summary>
    public async Task<CourseVersion?> FindPublishedOfCourseAsync(
        CourseIdentifier course,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Include(version => version.Chapters.OrderBy(chapter => EF.Property<int>(
                chapter,
                ChapterConfiguration.Position)))
            .Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)
            .OrderByDescending(version => version.Number)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CourseVersionIdentifier>> ListAnnouncedAsync(CancellationToken cancellationToken) =>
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
    private Task<TRead?> FindInOneSnapshotAsync<TRead>(
        IQueryable<TRead> versions,
        CancellationToken cancellationToken)
        where TRead : class =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            async cancellation =>
            {
                await using var snapshot = await context.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    cancellation);
                var found = await versions.SingleOrDefaultAsync(cancellation);
                await snapshot.CommitAsync(cancellation);
                return found;
            },
            cancellationToken);

    /// <summary>
    /// The version with its chapters, its questions and their options, each in its order. Split into one query per
    /// collection, so the chapters are not repeated for every question and option.
    /// </summary>
    private IQueryable<CourseVersion> WithContent(CourseVersionIdentifier id) =>
        context.Set<CourseVersion>()
            .Where(version => version.Id == id)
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
