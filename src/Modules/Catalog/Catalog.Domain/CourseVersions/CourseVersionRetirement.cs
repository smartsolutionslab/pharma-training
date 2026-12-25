using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// That Editorial retired a course version: an aggregate apart from the <see cref="CourseVersion"/>, so it is stored even
/// when it arrives before the version it retires. Stored once, never changed, raising nothing (docs/adr/0033).
/// </summary>
public sealed class CourseVersionRetirement : AggregateRoot<CourseVersionIdentifier>
{
    private CourseVersionRetirement(
        CourseVersionIdentifier id,
        CourseIdentifier courseId)
        : base(id) => CourseId = courseId;

    public CourseIdentifier CourseId { get; }

    public static CourseVersionRetirement Of(
        CourseVersionIdentifier id,
        CourseIdentifier courseId)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(courseId).IsNotNull();
        return new CourseVersionRetirement(id, courseId);
    }
}
