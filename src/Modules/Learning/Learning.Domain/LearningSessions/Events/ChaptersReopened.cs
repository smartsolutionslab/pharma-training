using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

/// <summary>The chapters of wrongly answered questions open again after the attempts ran out.</summary>
public sealed record ChaptersReopened(
    LearningSessionIdentifier Session,
    IReadOnlyList<ChapterIdentifier> Chapters,
    Timestamp ReopenedAt) : IDomainEvent;
