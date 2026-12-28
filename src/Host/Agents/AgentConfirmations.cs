using System.Text.Json;
using AGUI.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// The host verifies a confirmation before anything reaches the dispatcher (docs/adr/0059). The open calls are the
/// tool calls of the history's last assistant turn (its assistant and tool messages) that no tool message answers. An
/// approval is read from the run's <c>resume</c> alone, never from a message or the state: each entry is a tool
/// approval (<c>resolved</c>, with <c>approved</c> and the <c>toolCall</c>'s id, name and object of arguments) or a cancellation
/// (<c>cancelled</c>, with <c>metadata.toolCallId</c>), names an open call, answers no call another entry answers, and
/// together they answer every open call; otherwise the run is refused as <see cref="AgentConfirmationInvalid"/>, and a
/// cancellation that names no call as <see cref="AgentRunContentUnsupported"/>, as anything else the host does not take. An
/// approval whose name or arguments (as JSON values) differ from its open call's is refused as
/// <see cref="AgentConfirmationMismatch"/>; a decline runs nothing, so its name and arguments are not compared and it
/// is never confirmed. A run without <c>resume</c> passes as before, its open calls answered as
/// interrupted.
/// What it passes on has no tools the browser declares; no approved or declined call in the history, which the
/// function-invoking client re-creates from the approval kept in <c>resume</c>; and, for a cancelled call, the result
/// <see cref="NotConfirmed"/> in its place. Every approved call is confirmed for the request
/// (<see cref="ConfirmedToolCalls"/>), so the command's tool sends exactly that call, once.
/// </summary>
public static class AgentConfirmations
{
    /// <summary>The result a call the user did not confirm gets, for the model to read.</summary>
    public const string NotConfirmed = "Not confirmed: the user did not confirm this call, so nothing was sent.";

    public static Result<ConfirmedRun> Verify(
        RunAgentInput input,
        HttpContext context)
    {
        Ensure.That(input).IsNotNull();
        Ensure.That(context).IsNotNull();

        var open = OpenCalls(input.Messages);
        var entries = input.Resume ?? [];
        Dictionary<string, Answer> answers = [with(StringComparer.Ordinal)];
        foreach (var entry in entries)
        {
            if (entry.Status == ResumeStatus.Cancelled && CancelledCall(entry) is null)
            {
                return new AgentRunContentUnsupported();
            }

            if (Read(entry) is not { } answer || !open.ContainsKey(answer.CallId))
            {
                return new AgentConfirmationInvalid();
            }

            if (!answers.TryAdd(answer.CallId, answer)) return new AgentConfirmationInvalid();
        }

        if (entries.Count > 0 && answers.Count != open.Count) return new AgentConfirmationInvalid();

        List<Answer> resolved = [.. answers.Values.Where(answer => !answer.Cancelled)];
        if (resolved.Any(answer => answer.Approved && !Matches(open[answer.CallId], answer)))
        {
            return new AgentConfirmationMismatch();
        }

        HashSet<AGUIToolCall> removed = [.. resolved.Select(answer => open[answer.CallId])];
        Dictionary<string, string> results = [with(StringComparer.Ordinal)];
        foreach (var answer in answers.Values.Where(answer => answer.Cancelled))
        {
            results[answer.CallId] = NotConfirmed;
        }

        foreach (var answer in resolved.Where(answer => answer.Approved))
        {
            ConfirmedToolCalls.Confirm(
                context,
                answer.CallId,
                answer.Name,
                answer.Arguments);
        }

        var passed = new RunAgentInput
        {
            ThreadId = input.ThreadId,
            RunId = input.RunId,
            ProtocolVersion = input.ProtocolVersion,
            ParentRunId = input.ParentRunId,
            State = input.State,
            Messages = Without(input.Messages, removed),
            Tools = null,
            Context = input.Context,
            ForwardedProperties = input.ForwardedProperties,
            Resume = resolved.Count == 0 ? null : [.. resolved.Select(answer => answer.Entry)],
        };
        return new ConfirmedRun(passed, results);
    }

    /// <summary>
    /// The tool calls of the history's last assistant turn that no tool message of the turn answers, by call id: the
    /// turn is the assistant and tool messages around its last assistant message, up to another kind of message either
    /// side.
    /// </summary>
    private static Dictionary<string, AGUIToolCall> OpenCalls(IList<AGUIMessage> messages)
    {
        Dictionary<string, AGUIToolCall> open = [with(StringComparer.Ordinal)];
        var last = messages.Count - 1;
        while (last >= 0 && messages[last] is not AGUIAssistantMessage)
        {
            last--;
        }

        if (last < 0) return open;

        var first = last;
        while (first > 0 && messages[first - 1] is AGUIAssistantMessage or AGUIToolMessage)
        {
            first--;
        }

        var end = last;
        while (end + 1 < messages.Count && messages[end + 1] is AGUIToolMessage)
        {
            end++;
        }

        List<AGUIMessage> turn = [.. messages.Skip(first).Take(end - first + 1)];
        HashSet<string> answered =
            [with(StringComparer.Ordinal), .. turn.OfType<AGUIToolMessage>().Select(tool => tool.ToolCallId)];
        foreach (var call in turn.OfType<AGUIAssistantMessage>().SelectMany(assistant => assistant.ToolCalls ?? []))
        {
            if (!answered.Contains(call.Id))
            {
                open.TryAdd(call.Id, call);
            }
        }

        return open;
    }

    /// <summary>A resume entry as a tool approval or a cancellation of a call, or none when it is neither.</summary>
    private static Answer? Read(AGUIResume entry)
    {
        if (entry.Status == ResumeStatus.Cancelled)
        {
            if (CancelledCall(entry) is not { } cancelled) return null;

            var cancellation = new Answer(
                entry,
                cancelled,
                Cancelled: true,
                Approved: false,
                string.Empty,
                default);
            return cancellation;
        }

        if (entry.Status != ResumeStatus.Resolved
            || entry.Payload is not { ValueKind: JsonValueKind.Object } payload
            || !payload.TryGetProperty("approved", out var approved)
            || approved.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !payload.TryGetProperty("toolCall", out var call)
            || call.ValueKind != JsonValueKind.Object
            || Text(call, "callId") is not { Length: > 0 } callId
            || Text(call, "name") is not { } name
            || !call.TryGetProperty("arguments", out var arguments)
            || arguments.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var answer = new Answer(
            entry,
            callId,
            Cancelled: false,
            approved.GetBoolean(),
            name,
            arguments.Clone());
        return answer;
    }

    /// <summary>The id of the call a cancellation names, or none when it names no call.</summary>
    private static string? CancelledCall(AGUIResume entry) =>
        entry.Metadata is { ValueKind: JsonValueKind.Object } metadata
        && Text(metadata, "toolCallId") is { Length: > 0 } callId
            ? callId
            : null;

    private static string? Text(
        JsonElement element,
        string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Whether an approval names the open call's tool and holds its arguments: equal as JSON values (objects by
    /// property name regardless of order, arrays in order, numbers by value, strings ordinally).
    /// </summary>
    private static bool Matches(
        AGUIToolCall call,
        Answer answer)
    {
        if (!string.Equals(call.Function.Name, answer.Name, StringComparison.Ordinal)) return false;

        try
        {
            var written = string.IsNullOrWhiteSpace(call.Function.Arguments) ? "{}" : call.Function.Arguments;
            using var arguments = JsonDocument.Parse(written);
            return JsonElement.DeepEquals(arguments.RootElement, answer.Arguments);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The messages without the given calls; an assistant message left with neither text nor calls is dropped.
    /// </summary>
    private static List<AGUIMessage> Without(
        IList<AGUIMessage> messages,
        HashSet<AGUIToolCall> removed)
    {
        List<AGUIMessage> kept = [];
        foreach (var message in messages)
        {
            if (message is not AGUIAssistantMessage { ToolCalls: { } calls } assistant || !calls.Any(removed.Contains))
            {
                kept.Add(message);
                continue;
            }

            List<AGUIToolCall> left = [.. calls.Where(call => !removed.Contains(call))];
            if (left.Count == 0 && string.IsNullOrEmpty(assistant.Content)) continue;

            var keptMessage = new AGUIAssistantMessage
            {
                Id = assistant.Id,
                Metadata = assistant.Metadata,
                SubagentRunId = assistant.SubagentRunId,
                Name = assistant.Name,
                EncryptedValue = assistant.EncryptedValue,
                Content = assistant.Content,
                ToolCalls = left.Count == 0 ? null : left,
            };
            kept.Add(keptMessage);
        }

        return kept;
    }

    /// <summary>
    /// A resume entry's answer to a call: a cancellation, or an approval (or a refusal) with the name and arguments the
    /// panel showed.
    /// </summary>
    private sealed record Answer(
        AGUIResume Entry,
        string CallId,
        bool Cancelled,
        bool Approved,
        string Name,
        JsonElement Arguments);
}
