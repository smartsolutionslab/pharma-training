namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A learner Compliance did not assign the course to, by the name the user gave, with Compliance's code.</summary>
public sealed record AssistantRefusedLearnerDto(
    string Name,
    string Code);
