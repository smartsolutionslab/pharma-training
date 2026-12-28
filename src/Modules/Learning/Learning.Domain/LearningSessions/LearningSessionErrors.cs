namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>Everything the LearningSession aggregate refuses, each with its own code; the Application maps them to an ApiError.</summary>
public static class LearningSessionErrors
{
    public static RecordProgressError FinishedAlready(LearningSessionIdentifier session) => new SessionFinishedAlready(session);

    public static RecordProgressError ChapterNotInCourse(
        LearningSessionIdentifier session,
        ChapterIdentifier chapter) => new ChapterNotInCourse(session, chapter);

    /// <summary>An AttemptsExhausted named a chapter the session does not have: a fault, never skipped.</summary>
    public static DomainError FailedChapterNotInCourse(
        LearningSessionIdentifier session,
        ChapterIdentifier chapter) => new ChapterNotInCourse(session, chapter);

    public static RecordProgressError ProgressTooFast(
        LearningSessionIdentifier session,
        ChapterIdentifier chapter) => new ProgressTooFast(session, chapter);
}
