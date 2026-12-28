using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

/// <summary>A learner started a session on a course version, with its chapters by kind. Becomes LearningSessionStartedV1 when the session is created.</summary>
public sealed record SessionStarted(
    LearningSessionIdentifier Session,
    PersonIdentifier Learner,
    CourseIdentifier Course,
    CourseVersionIdentifier CourseVersion,
    IReadOnlyList<ChapterIdentifier> TextChapters,
    IReadOnlyList<ChapterIdentifier> PdfChapters,
    IReadOnlyList<ChapterIdentifier> VideoChapters,
    Timestamp StartedAt) : IDomainEvent;
