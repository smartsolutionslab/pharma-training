using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

/// <summary>Every chapter of the session is worked through, so its test unlocks. Becomes ContentCompletedV1.</summary>
public sealed record ContentCompleted(
    LearningSessionIdentifier Session,
    PersonIdentifier Learner,
    CourseIdentifier Course,
    CourseVersionIdentifier CourseVersion,
    Timestamp CompletedAt) : IDomainEvent;
