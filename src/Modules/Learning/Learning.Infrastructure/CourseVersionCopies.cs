using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure;

/// <summary>Learning's local copy of the published course versions and their retirements, in its own tables; the module's unit of work saves what is added.</summary>
public sealed class CourseVersionCopies(LearningDbContext context) : ICourseVersionCopies
{
    public Task<bool> ExistsAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken)
    {
        Ensure.That(version).IsNotNull();

        return context.Set<CourseVersionCopy>().AnyAsync(copy => copy.Id == version.Value, cancellationToken);
    }

    public void Add(CourseVersionCopy version)
    {
        Ensure.That(version).IsNotNull();

        context.Add(version);
    }

    public async Task<CourseVersionCopy?> FindAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken)
    {
        Ensure.That(version).IsNotNull();

        return await context.Set<CourseVersionCopy>()
            .AsNoTracking()
            .Include(copy => copy.Chapters.OrderBy(chapter => chapter.Position).ThenBy(chapter => chapter.ChapterId))
            .SingleOrDefaultAsync(copy => copy.Id == version.Value, cancellationToken) is { } found
            ? found
            : null;
    }

    public async Task<VideoDuration?> FindVideoDurationAsync(
        CourseVersionIdentifier version,
        ChapterIdentifier chapter,
        CancellationToken cancellationToken)
    {
        Ensure.That(version).IsNotNull();
        Ensure.That(chapter).IsNotNull();

        var seconds = await context.Set<CourseVersionChapterCopy>()
            .AsNoTracking()
            .Where(copy => copy.CourseVersionId == version.Value && copy.ChapterId == chapter.Value && copy.Kind == ChapterKind.Video)
            .Select(copy => copy.VideoDurationSeconds)
            .SingleOrDefaultAsync(cancellationToken);
        if (seconds is { } found) return VideoDuration.From(found);

        return null;
    }

    public Task<bool> IsRetiredAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken)
    {
        Ensure.That(version).IsNotNull();

        return context.Set<CourseVersionRetirement>().AnyAsync(
            retirement => retirement.CourseVersionId == version.Value,
            cancellationToken);
    }

    public void Add(CourseVersionRetirement retirement)
    {
        Ensure.That(retirement).IsNotNull();

        context.Add(retirement);
    }

    public async Task<IReadOnlyList<ChapterPlacement>> ListPlacementsAsync(
        ChapterIdentifier chapter,
        CancellationToken cancellationToken)
    {
        Ensure.That(chapter).IsNotNull();

        return await context.Set<CourseVersionChapterCopy>()
            .AsNoTracking()
            .Where(copied => copied.ChapterId == chapter.Value)
            .Join(
                context.Set<CourseVersionCopy>(),
                copied => copied.CourseVersionId,
                version => version.Id,
                (copied, version) => new ChapterPlacement(version.Id, version.VersionNumber, copied.Kind))
            .ToListAsync(cancellationToken);
    }
}
