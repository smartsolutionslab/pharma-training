using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// The chapters with text a model call sends, in the version's order, the chapters it leaves out and the PDF chapters
/// whose text is cut at a limit, each in the version's order.
/// </summary>
public sealed record ChapterTextSelection(
    IReadOnlyList<ChapterText> Texts,
    IReadOnlyList<ChapterIdentifier> LeftOutChapters,
    IReadOnlyList<ChapterIdentifier> TruncatedChapters);
