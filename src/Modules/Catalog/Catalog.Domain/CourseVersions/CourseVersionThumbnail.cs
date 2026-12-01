namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// That Catalog holds its own copy of a course version's thumbnail, of the type recorded: a row is written only once the
/// copy is there, so a row means the image can be read. Kept apart from the version, so it is stored even when the
/// thumbnail arrives before the version (docs/adr/0051).
/// </summary>
public sealed class CourseVersionThumbnail
{
    public Guid CourseVersionId { get; set; }

    public ThumbnailType Type { get; set; }
}
