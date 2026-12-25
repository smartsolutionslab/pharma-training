using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure;

/// <summary>
/// The course versions, their chapters, their retirements and their thumbnails. The module's unit of work saves what is added; nothing
/// is ever updated, so two deliveries of one version race only on its primary key.
/// </summary>
public sealed class CourseVersionStore(CatalogDbContext context) : ICourseVersionStore
{
    public Task<bool> ExistsAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersion>().AnyAsync(version => version.Id == courseVersionId, cancellationToken);

    public void Add(CourseVersion version) => context.Add(version);

    public Task<bool> IsRetiredAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersionRetirement>().AnyAsync(
            retirement => retirement.Id == courseVersionId,
            cancellationToken);

    public void Add(CourseVersionRetirement retirement) => context.Add(retirement);

    public async Task<Option<CourseVersion>> FindAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersion>()
            .AsNoTracking()
            .Include(version => version.Chapters.OrderBy(chapter => chapter.Position).ThenBy(chapter => chapter.Id))
            .SingleOrDefaultAsync(version => version.Id == courseVersionId, cancellationToken) is { } version
            ? Option<CourseVersion>.Some(version)
            : Option<CourseVersion>.None;

    public Task<bool> HasNewerVersionAsync(
        CourseIdentifier courseId,
        VersionNumber versionNumber,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersion>().AnyAsync(
            version => version.CourseId == courseId && version.VersionNumber > versionNumber,
            cancellationToken);

    public async Task<PagedResult<CourseVersion>> ListCurrentAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var versions = context.Set<CourseVersion>().AsNoTracking();
        var retirements = context.Set<CourseVersionRetirement>();
        // A course's current version is its highest, and the course is listed only while that one is not retired.
        var current = versions
            .Where(version => !retirements.Any(retirement => retirement.Id == version.Id))
            .Where(version => !versions.Any(other => other.CourseId == version.CourseId && other.VersionNumber > version.VersionNumber));
        var total = await current.CountAsync(cancellationToken);
        var items = await current
            .OrderBy(version => version.Title)
            .ThenBy(version => version.CourseId)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .ToListAsync(cancellationToken);
        return new PagedResult<CourseVersion>(items, total, page.Value, pageSize.Value);
    }

    public Task<bool> HasThumbnailAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersionThumbnail>().AnyAsync(
            thumbnail => thumbnail.Id == courseVersionId,
            cancellationToken);

    public void Add(CourseVersionThumbnail thumbnail) => context.Add(thumbnail);

    public async Task<Option<CourseVersionThumbnail>> FindThumbnailAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        await context.Set<CourseVersionThumbnail>()
            .AsNoTracking()
            .SingleOrDefaultAsync(
                thumbnail => thumbnail.Id == courseVersionId,
                cancellationToken) is { } thumbnail
            ? Option<CourseVersionThumbnail>.Some(thumbnail)
            : Option<CourseVersionThumbnail>.None;

    public async Task<IReadOnlyList<CourseVersionThumbnail>> FindThumbnailsAsync(
        IReadOnlyCollection<CourseVersionIdentifier> courseVersionIds,
        CancellationToken cancellationToken)
    {
        Ensure.That(courseVersionIds).IsNotNull();

        return await context.Set<CourseVersionThumbnail>()
            .AsNoTracking()
            .Where(thumbnail => courseVersionIds.Contains(thumbnail.Id))
            .ToListAsync(cancellationToken);
    }
}
