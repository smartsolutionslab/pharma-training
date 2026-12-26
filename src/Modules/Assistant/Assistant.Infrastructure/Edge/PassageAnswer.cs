namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A passage Editorial found; its course version is not read.</summary>
internal sealed record PassageAnswer(
    Guid CourseId,
    Guid ChapterId,
    string CourseTitle,
    string ChapterTitle,
    string Text);
