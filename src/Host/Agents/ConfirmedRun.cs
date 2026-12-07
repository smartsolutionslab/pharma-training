using AGUI.Abstractions;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// A run whose confirmations the host verified: the input it passes on, and the result each call the user did not
/// confirm gets in the history, by call id (<see cref="InterruptedToolCalls"/>).
/// </summary>
public sealed record ConfirmedRun(
    RunAgentInput Input,
    IReadOnlyDictionary<string, string> Results);
