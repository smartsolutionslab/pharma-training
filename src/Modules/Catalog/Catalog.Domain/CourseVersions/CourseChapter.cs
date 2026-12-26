using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A chapter of a stored course version, inside its <see cref="CourseVersion"/>. Its id is unique only within the
/// version: the next version of the course may repeat it, so never compare chapters of different versions.
/// </summary>
public sealed class CourseChapter : Entity<ChapterIdentifier>
{
    private CourseChapter(
        ChapterIdentifier id,
        CourseVersionIdentifier courseVersionId,
        ChapterPosition position,
        ChapterTitle title,
        ChapterKind kind,
        VideoDuration? videoDurationSeconds,
        ChapterText? text,
        ChapterFile? file)
        : base(id)
    {
        CourseVersionId = courseVersionId;
        Position = position;
        Title = title;
        Kind = kind;
        VideoDurationSeconds = videoDurationSeconds;
        Text = text;
        File = file;
    }

    public CourseVersionIdentifier CourseVersionId { get; }

    /// <summary>The 1-based reading order.</summary>
    public ChapterPosition Position { get; }

    public ChapterTitle Title { get; }

    public ChapterKind Kind { get; }

    /// <summary>The required viewing length of a video chapter; null for any other kind.</summary>
    public VideoDuration? VideoDurationSeconds { get; }

    /// <summary>The Markdown of a text chapter; null for any other kind.</summary>
    public ChapterText? Text { get; }

    /// <summary>The blob reference of a PDF or video chapter; kept, never answered.</summary>
    public ChapterFile? File { get; }

    /// <summary>
    /// The chapter as Editorial published it. Its kind and its content are not checked against each other: Catalog
    /// stored every combination Editorial sent, and a stored row is read back through this type.
    /// </summary>
    public static CourseChapter Of(
        CourseVersionIdentifier courseVersionId,
        ChapterIdentifier id,
        ChapterPosition position,
        ChapterTitle title,
        ChapterKind kind,
        VideoDuration? videoDurationSeconds,
        ChapterText? text,
        ChapterFile? file)
    {
        Ensure.That(courseVersionId).IsNotNull();
        Ensure.That(id).IsNotNull();
        Ensure.That(position).IsNotNull();
        Ensure.That(title).IsNotNull();
        return new CourseChapter(id, courseVersionId, position, title, kind, videoDurationSeconds, text, file);
    }
}
