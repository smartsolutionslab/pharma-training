using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// That Catalog holds its own copy of a course version's thumbnail, of the type recorded: recorded only once the copy is
/// there, so it means the image can be read. An aggregate apart from the <see cref="CourseVersion"/>, so it is stored
/// even when the thumbnail arrives before the version (docs/adr/0051). Stored once, never changed, raising nothing.
/// </summary>
public sealed class CourseVersionThumbnail : AggregateRoot<CourseVersionIdentifier>
{
    private CourseVersionThumbnail(
        CourseVersionIdentifier id,
        ThumbnailType type)
        : base(id) => Type = type;

    public ThumbnailType Type { get; }

    public static CourseVersionThumbnail Recorded(
        CourseVersionIdentifier id,
        ThumbnailType type)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That((int)type, nameof(type)).Satisfies(_ => Enum.IsDefined(type), "must be Png, Jpeg or Webp.");
        return new CourseVersionThumbnail(id, type);
    }
}
