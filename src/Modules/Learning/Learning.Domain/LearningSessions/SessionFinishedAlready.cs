namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

public sealed record SessionFinishedAlready(LearningSessionIdentifier Session)
    : DomainError("learning.session-finished", "This learning session is already finished.");
