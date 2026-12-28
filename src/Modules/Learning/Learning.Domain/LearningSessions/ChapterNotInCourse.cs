namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

public sealed record ChapterNotInCourse(
    LearningSessionIdentifier Session,
    ChapterIdentifier Chapter)
    : DomainError("learning.chapter-not-in-course", "This chapter does not belong to this course version.");
