using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>
/// An examination as its inline view saw it open (ADR 0064): its session, learner and course version, and every attempt
/// the view saw start, oldest first. A stream older than the projection has none.
/// </summary>
public sealed record ViewedExamination(
    LearningSessionIdentifier Session,
    PersonIdentifier Learner,
    CourseVersionIdentifier CourseVersion,
    IReadOnlyList<ViewedAttempt> Attempts);
