using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// The tool calls the host confirmed in this HTTP request, after it checked the user's approval in the agent panel
/// against the call the conversation holds (docs/adr/0059). A command made a tool with
/// <see cref="DispatcherTool.ForConfirmedCommand"/> is sent only for a call recorded here with its id, its name and
/// equal arguments, and each confirmation is used once: an approval that reached the function-invoking client any other
/// way sends nothing.
/// </summary>
public static class ConfirmedToolCalls
{
    /// <summary>The key of the request's confirmations in <see cref="HttpContext.Items"/>, an object no one else holds.</summary>
    private static readonly object Key = new();

    /// <summary>Records that the user confirmed the call <paramref name="callId"/>, as the panel showed it, in this request.</summary>
    /// <param name="context">The HTTP request the agent runs in.</param>
    /// <param name="callId">The id of the tool call the user confirmed.</param>
    /// <param name="name">The tool's name, as the call the user confirmed names it.</param>
    /// <param name="arguments">The call's arguments, a JSON object, as the call the user confirmed holds them.</param>
    public static void Confirm(
        HttpContext context,
        string callId,
        string name,
        JsonElement arguments)
    {
        Ensure.That(context).IsNotNull();
        Ensure.That(callId).IsNotNullOrWhiteSpace();
        Ensure.That(name).IsNotNullOrWhiteSpace();

        var confirmations = Of(context);
        lock (confirmations)
        {
            confirmations[callId] = new Confirmation(name, arguments.Clone());
        }
    }

    /// <summary>
    /// Whether the host confirmed the call <paramref name="callId"/> in the current HTTP request with this name and equal
    /// arguments, and no call used that confirmation yet. Looking a call id up uses its confirmation, matched or not.
    /// </summary>
    internal static bool TryConsume(
        string callId,
        string name,
        IDictionary<string, object?> arguments)
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context is null || context.Items[Key] is not Dictionary<string, Confirmation> confirmations) return false;

        Confirmation? confirmation;
        lock (confirmations)
        {
            if (!confirmations.Remove(callId, out confirmation)) return false;
        }

        return string.Equals(confirmation.Name, name, StringComparison.Ordinal) && JsonElement.DeepEquals(
            confirmation.Arguments,
            JsonSerializer.SerializeToElement(arguments, AIJsonUtilities.DefaultOptions));
    }

    private static Dictionary<string, Confirmation> Of(HttpContext context)
    {
        if (context.Items[Key] is Dictionary<string, Confirmation> confirmations) return confirmations;

        Dictionary<string, Confirmation> created = [];
        context.Items[Key] = created;
        return created;
    }

    /// <summary>A confirmed call's name and arguments.</summary>
    private sealed record Confirmation(
        string Name,
        JsonElement Arguments);
}
