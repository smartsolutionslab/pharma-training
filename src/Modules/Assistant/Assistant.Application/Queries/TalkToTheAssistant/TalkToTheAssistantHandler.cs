using System.Globalization;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.TalkToTheAssistant;

/// <summary>
/// Runs the assistant on the conversation and hands back its updates as they come: text, tool calls and their results.
/// Every update is the model's output, untrusted input: the panel shows it as text and never executes it. The panel's
/// state is untrusted too: only a <c>pharmacyId</c> that parses as a non-empty Guid is read from it, and it reaches the
/// model as one user-role context message before the conversation, never in the instructions (#616 D12), and it bounds
/// where the run's tools may read and assign (<see cref="AssistantRun"/>, #662, #684).
/// </summary>
public sealed partial class TalkToTheAssistantHandler(
    IChatClient model,
    IDispatcher dispatcher,
    AssistantRun run,
    ILogger<TalkToTheAssistantHandler> logger)
    : IQueryHandler<TalkToTheAssistant, Result<IAsyncEnumerable<ChatResponseUpdate>>>
{
    private const string PharmacyProperty = "pharmacyId";

    public Task<Result<IAsyncEnumerable<ChatResponseUpdate>>> HandleAsync(
        TalkToTheAssistant query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        // The tools this run sends stay in the selected pharmacy: the request's AssistantRun is the one they see (#662).
        var pharmacy = SelectedPharmacy(query.State);
        run.StartAgentRun(pharmacy);
        var messages = PharmacyContext.Before(pharmacy, query.Messages);
        var updates = AssistantAgent.Create(
            model,
            dispatcher).RunStreamingAsync(
            messages,
            cancellationToken: cancellationToken).AsChatResponseUpdatesAsync();
        return Task.FromResult<Result<IAsyncEnumerable<ChatResponseUpdate>>>(new(updates));
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "The panel's state named a pharmacyId that is no pharmacy (a {ValueKind}); it is ignored.")]
    private static partial void LogInvalidPharmacy(
        ILogger logger,
        JsonValueKind valueKind);

    /// <summary>The pharmacy the panel's state names, when it is an object whose pharmacyId is a non-empty Guid.</summary>
    private PharmacyIdentifier? SelectedPharmacy(JsonElement? state)
    {
        if (state is not { ValueKind: JsonValueKind.Object } json) return null;
        if (!json.TryGetProperty(PharmacyProperty, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String
            && PharmacyIdentifier.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var pharmacy))
        {
            return pharmacy;
        }

        LogInvalidPharmacy(logger, value.ValueKind);
        return null;
    }
}
