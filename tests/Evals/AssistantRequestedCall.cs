using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// A tool call of the model's last turn when the assistant's run ended asking the user to confirm (#616 T23): one to
/// confirm, or another call of that turn, held back with it. The tool's name and the arguments the model gave it,
/// as JSON. Nothing ran for it.
/// </summary>
public sealed record AssistantRequestedCall(
    string Name,
    JsonElement Arguments);
