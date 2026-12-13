namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;

/// <summary>An attempt just started, and the learning session by which its examination is read: what the start answers.</summary>
public sealed record AssessmentStartedAttemptDto(
    Guid SessionId,
    AssessmentAttemptDto Attempt);
