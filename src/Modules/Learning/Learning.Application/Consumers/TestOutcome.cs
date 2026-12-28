using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What one of Assessment's test outcomes says about the session it concerns.</summary>
internal sealed record TestOutcome(
    TestOutcomeKind Kind,
    LearningSessionIdentifier Session,
    PersonIdentifier Learner,
    CourseIdentifier Course,
    CourseVersionIdentifier CourseVersion);
