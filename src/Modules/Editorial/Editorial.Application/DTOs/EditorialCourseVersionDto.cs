namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>
/// A course version with its chapters and its questions in order and its test blueprint, as the module's endpoints answer
/// it, with its description, null until an editor sets one, and a fifteen-minute read URL on its thumbnail, signed as an
/// attachment of the image's type, null while it has none (#503).
/// </summary>
public sealed record EditorialCourseVersionDto(
    Guid Id,
    Guid CourseId,
    int Number,
    string Title,
    EditorialCourseVersionStatus Status,
    IReadOnlyList<EditorialChapterDto> Chapters,
    IReadOnlyList<EditorialQuestionDto> Questions,
    EditorialTestBlueprintDto Blueprint,
    string? Description,
    Uri? ThumbnailUrl);
