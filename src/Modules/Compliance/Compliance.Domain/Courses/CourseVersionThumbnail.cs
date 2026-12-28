using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

/// <summary>
/// That Compliance holds its own copy of a course version's thumbnail, of the type recorded: recorded only once the copy
/// is there, so it means the image can be read. Kept apart from the <see cref="CourseVersion"/>, as a retirement is, so
/// it is stored even when the thumbnail arrives before the version (docs/adr/0051).
/// </summary>
public sealed class CourseVersionThumbnail : Entity<CourseVersionIdentifier>
{
    private CourseVersionThumbnail(
        CourseVersionIdentifier id,
        ThumbnailType type)
        : base(id) => Type = type;

    public ThumbnailType Type { get; }

    public static CourseVersionThumbnail Of(
        CourseVersionIdentifier id,
        ThumbnailType type)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That((int)type, nameof(type)).Satisfies(_ => Enum.IsDefined(type), "must be Png, Jpeg or Webp.");
        return new CourseVersionThumbnail(id, type);
    }
}
