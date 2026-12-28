using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

/// <summary>
/// Compliance's copy of a course version Editorial published: its course, number, title, validity and description, if any. Editorial owns
/// it; Compliance stores it once, as it first arrived, and never changes it. Whether it is retired is a
/// <see cref="CourseVersionRetirement"/> of its own.
/// </summary>
public sealed class CourseVersion : Entity<CourseVersionIdentifier>
{
    private CourseVersion(
        CourseVersionIdentifier id,
        CourseIdentifier course,
        VersionNumber number,
        CourseTitle title,
        ValidityMonths validity,
        CourseDescription? description)
        : base(id)
    {
        Course = course;
        Number = number;
        Title = title;
        Validity = validity;
        Description = description;
    }

    public CourseIdentifier Course { get; }

    public VersionNumber Number { get; }

    public CourseTitle Title { get; }

    public ValidityMonths Validity { get; }

    /// <summary>The course's description as Editorial published it with this version; none when it had none or came as V1.</summary>
    public CourseDescription? Description { get; }

    public static CourseVersion Published(
        CourseVersionIdentifier id,
        CourseIdentifier course,
        VersionNumber number,
        CourseTitle title,
        ValidityMonths validity,
        CourseDescription? description = null)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(course).IsNotNull();
        Ensure.That(number).IsNotNull();
        Ensure.That(title).IsNotNull();
        Ensure.That(validity).IsNotNull();
        return new CourseVersion(id, course, number, title, validity, description);
    }
}
