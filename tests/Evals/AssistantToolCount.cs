namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// One count the assistant's tool returned while the agent ran: the text the agent gave it, and its count.
/// </summary>
public sealed record AssistantToolCount(
    string Text,
    int Count);
