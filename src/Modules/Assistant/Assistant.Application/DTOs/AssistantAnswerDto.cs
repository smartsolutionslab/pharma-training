namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>
/// The assistant's answer to one question (#616 D13): the model's text, untrusted and shown as text only, and the course
/// chapters the run's own searches found.
/// </summary>
public sealed record AssistantAnswerDto(
    string Text,
    IReadOnlyList<AssistantAnswerSourceDto> Sources);
