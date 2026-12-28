using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A course version Editorial published, as Catalog keeps it: stored once with its chapters, never changed, raising
/// nothing (docs/adr/0033). A course's current version is its highest version number while that version is not retired;
/// every older version reads as superseded. Its retirement and its thumbnail are aggregates of their own, since either
/// may arrive before it.
/// </summary>
public sealed class CourseVersion : AggregateRoot<CourseVersionIdentifier>
{
    /// <summary>The longest description Editorial accepts, in UTF-16 code units (<c>string.Length</c>).</summary>
    public const int DescriptionMaxLength = CourseDescription.MaxLength;

    private readonly List<CourseChapter> chapters = [];

    private CourseVersion(
        CourseVersionIdentifier id,
        CourseIdentifier courseId,
        VersionNumber versionNumber,
        CourseTitle title,
        ValidityMonths validityMonths,
        CourseDescription? description)
        : base(id)
    {
        CourseId = courseId;
        VersionNumber = versionNumber;
        Title = title;
        ValidityMonths = validityMonths;
        Description = description;
    }

    public CourseIdentifier CourseId { get; }

    public VersionNumber VersionNumber { get; }

    public CourseTitle Title { get; }

    public ValidityMonths ValidityMonths { get; }

    /// <summary>The course's description as Editorial published it with this version; null when it had none or came as V1.</summary>
    public CourseDescription? Description { get; }

    /// <summary>A read-only view: a cast does not lead back to the list behind it.</summary>
    public IReadOnlyList<CourseChapter> Chapters => chapters.AsReadOnly();

    /// <summary>
    /// The version as Editorial published it. Each chapter must be this version's, and each once: the consumer refuses a
    /// message that breaks either first, by the field's name; this is the backstop.
    /// </summary>
    public static CourseVersion Published(
        CourseVersionIdentifier id,
        CourseIdentifier courseId,
        VersionNumber versionNumber,
        CourseTitle title,
        ValidityMonths validityMonths,
        CourseDescription? description,
        IReadOnlyList<CourseChapter> chapters)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(courseId).IsNotNull();
        Ensure.That(versionNumber).IsNotNull();
        Ensure.That(title).IsNotNull();
        Ensure.That(validityMonths).IsNotNull();
        Ensure.That(chapters).IsNotNull();
        foreach (var chapter in chapters)
        {
            Ensure.That(chapter, nameof(chapters)).IsNotNull();
        }

        Ensure.That(chapters.Count, nameof(chapters)).Satisfies(
            _ => chapters.All(chapter => chapter.CourseVersionId == id),
            $"must all be chapters of the version {id}.");
        Ensure.That(chapters.Count, nameof(chapters)).Satisfies(
            _ => chapters.Select(chapter => chapter.Id).Distinct().Count() == chapters.Count,
            "A chapter id may appear once in a version.");

        var version = new CourseVersion(id, courseId, versionNumber, title, validityMonths, description);
        version.chapters.AddRange(chapters);
        return version;
    }
}
