using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>The session a start answers, and whether this start created or resumed it.</summary>
public sealed record LearningSessionStart(
    LearningSessionIdentifier Id,
    SessionStartOutcome Outcome);
