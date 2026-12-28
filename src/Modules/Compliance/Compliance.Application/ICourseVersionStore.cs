using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;

/// <summary>
/// Compliance's copies of Editorial's course versions and their retirements; implemented in its Infrastructure project.
/// What is added is saved when the module's unit of work commits; the consumers never change what they stored.
/// </summary>
public interface ICourseVersionStore
{
    Task<bool> ExistsAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken);

    /// <summary>The version stored with that number for the course, whatever its id; none while there is none.</summary>
    Task<CourseVersionIdentifier?> FindByNumberAsync(
        CourseIdentifier course,
        VersionNumber number,
        CancellationToken cancellationToken);

    void Add(CourseVersion version);

    Task<bool> IsRetiredAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken);

    void Add(CourseVersionRetirement retirement);

    /// <summary>The course from the versions and retirements stored for it, for a read; none while no version has arrived.</summary>
    Task<PublishedCourse?> FindCourseAsync(
        CourseIdentifier course,
        CancellationToken cancellationToken);

    /// <summary>Each of the courses as <see cref="FindCourseAsync"/> reads it; a course without a stored version is left out.</summary>
    Task<IReadOnlyList<PublishedCourse>> FindCoursesAsync(
        IReadOnlyCollection<CourseIdentifier> courses,
        CancellationToken cancellationToken);

    /// <summary>Whether Compliance recorded its copy of the version's thumbnail.</summary>
    Task<bool> HasThumbnailAsync(
        CourseVersionIdentifier version,
        CancellationToken cancellationToken);

    void Add(CourseVersionThumbnail thumbnail);

    /// <summary>The recorded thumbnails of the versions given, in one query, for a read: nothing that changes them is saved.</summary>
    Task<IReadOnlyList<CourseVersionThumbnail>> FindThumbnailsAsync(
        IReadOnlyCollection<CourseVersionIdentifier> versions,
        CancellationToken cancellationToken);
}
