using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Infrastructure;

/// <summary>
/// The course versions and their retirements. The module's unit of work saves what is added; nothing is ever updated,
/// so two deliveries of one event race only on its primary key.
/// </summary>
public sealed class CourseVersionStore(ComplianceDbContext context) : ICourseVersionStore
{
    public Task<bool> ExistsAsync(
        CourseVersionId version,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersion>().AnyAsync(stored => stored.Id == version, cancellationToken);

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

    public void Add(CourseVersion version) => context.Add(version);

    public Task<bool> IsRetiredAsync(
        CourseVersionId version,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersionRetirement>().AnyAsync(retirement => retirement.Id == version, cancellationToken);

    public void Add(CourseVersionRetirement retirement) => context.Add(retirement);

    public async Task<Option<PublishedCourse>> FindCourseAsync(
        CourseId course,
        CancellationToken cancellationToken)
    {
        var versions = await context.Set<CourseVersion>().AsNoTracking().Where(version => version.Course == course).ToListAsync(cancellationToken);
        var retirements = await context.Set<CourseVersionRetirement>().AsNoTracking().Where(retirement => retirement.Course == course).ToListAsync(cancellationToken);
        return PublishedCourse.Of(course, versions, retirements);
    }

    public async Task<IReadOnlyList<PublishedCourse>> FindCoursesAsync(
        IReadOnlyCollection<CourseId> courses,
        CancellationToken cancellationToken)
    {
        Ensure.That(courses).IsNotNull();

        List<CourseId> asked = [.. courses.Distinct()];
        var versions = await context.Set<CourseVersion>().AsNoTracking().Where(version => asked.Contains(version.Course)).ToListAsync(cancellationToken);
        var retirements = await context.Set<CourseVersionRetirement>().AsNoTracking().Where(retirement => asked.Contains(retirement.Course)).ToListAsync(cancellationToken);
        var versionsOf = versions.ToLookup(version => version.Course);
        var retirementsOf = retirements.ToLookup(retirement => retirement.Course);

        List<PublishedCourse> found = [];
        foreach (var course in asked)
        {
            var published = PublishedCourse.Of(course, [.. versionsOf[course]], [.. retirementsOf[course]]);
            if (published.HasValue)
            {
                found.Add(published.Value);
            }
        }

        return found;
    }

    public Task<bool> HasThumbnailAsync(
        CourseVersionId version,
        CancellationToken cancellationToken) =>
        context.Set<CourseVersionThumbnail>().AnyAsync(thumbnail => thumbnail.Id == version, cancellationToken);

    public void Add(CourseVersionThumbnail thumbnail) => context.Add(thumbnail);

    public async Task<IReadOnlyList<CourseVersionThumbnail>> FindThumbnailsAsync(
        IReadOnlyCollection<CourseVersionId> versions,
        CancellationToken cancellationToken)
    {
        Ensure.That(versions).IsNotNull();

        List<CourseVersionId> asked = [.. versions.Distinct()];
        return await context.Set<CourseVersionThumbnail>().AsNoTracking().Where(thumbnail => asked.Contains(thumbnail.Id)).ToListAsync(cancellationToken);
    }
}
