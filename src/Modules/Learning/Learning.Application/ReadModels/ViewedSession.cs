using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

/// <summary>
/// A learning session as its inline view keeps it, in the transaction of its events: what the start looks up by learner
/// and version, and what a session's reads answer.
/// </summary>
public sealed record ViewedSession(
    LearningSessionIdentifier Id,
    PersonIdentifier Learner,
    CourseIdentifier Course,
    CourseVersionIdentifier CourseVersion,
    SessionStatus Status,
    Timestamp StartedAt,
    IReadOnlyList<ViewedChapter> Chapters);
