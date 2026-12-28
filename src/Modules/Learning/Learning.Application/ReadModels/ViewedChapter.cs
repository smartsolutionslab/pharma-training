using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

/// <summary>A chapter of a <see cref="ViewedSession"/>: its kind, the furthest progress stored and whether it counts as worked through.</summary>
public sealed record ViewedChapter(
    ChapterIdentifier Id,
    ChapterKind Kind,
    ProgressPercent Progress,
    ChapterCompletion Completion);
