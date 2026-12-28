namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A passage Editorial found; its course version is not read.</summary>
[HoldsPrimitives("Editorial's JSON for a passage it found; PassageAnswerMappings reads it.")]
internal sealed record PassageAnswer(
    Guid CourseId,
    Guid ChapterId,
    string CourseTitle,
    string ChapterTitle,
    string Text);
