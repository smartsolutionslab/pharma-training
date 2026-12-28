using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// A chapter with text a model call sends: its id, its title, its kind (<see cref="ChapterKind.Text"/> for an editor's
/// Markdown, <see cref="ChapterKind.Pdf"/> for a PDF's extracted text) and the text itself.
/// </summary>
public sealed record ChapterText(
    ChapterIdentifier Id,
    ChapterTitle Title,
    ChapterKind Kind,
    ChapterBody Text);
