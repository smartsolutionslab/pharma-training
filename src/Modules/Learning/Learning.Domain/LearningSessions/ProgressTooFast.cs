namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

public sealed record ProgressTooFast(
    LearningSessionIdentifier Session,
    ChapterIdentifier Chapter)
    : DomainError("learning.progress-too-fast", "The reported progress grows faster than the video can be played.");
