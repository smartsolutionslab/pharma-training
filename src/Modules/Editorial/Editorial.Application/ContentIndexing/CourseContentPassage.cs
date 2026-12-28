namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// One passage of a published course version to index (#616 D3): its key names the course, the version, the chapter and
/// its number in the chapter; its text is a header line with the course and chapter title, a blank line and the piece.
/// </summary>
public sealed record CourseContentPassage(
    PassageKey Key,
    PassageText Text);
