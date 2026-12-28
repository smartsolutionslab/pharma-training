namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// A chapter as a prompt shows it to the model, in this order: its number among the chapters sent, its title, its source
/// as the instruction names it (<c>text</c> or <c>pdf</c>) and its text.
/// </summary>
public sealed record PromptChapterDto(
    int Number,
    string Title,
    string Source,
    string Text);
