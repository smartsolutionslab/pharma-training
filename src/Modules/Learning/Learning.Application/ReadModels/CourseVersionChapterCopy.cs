using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

/// <summary>A chapter of Learning's local copy of a course version: where it stands in reading order and what it holds.</summary>
public sealed class CourseVersionChapterCopy
{
    public required CourseVersionIdentifier CourseVersionId { get; set; }

    public required ChapterIdentifier ChapterId { get; set; }

    public required ChapterPosition Position { get; set; }

    public required ChapterKind Kind { get; set; }

    public VideoDuration? VideoDurationSeconds { get; set; }
}
