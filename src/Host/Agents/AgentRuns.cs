using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AGUI.Abstractions;
using AGUI.Server;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// One run of an agent for the agent panel. The endpoint only translates: AG-UI's input becomes the agent's query, sent
/// through the dispatcher like any other request, and the query's updates become AG-UI events. It never runs an agent.
/// </summary>
public static partial class AgentRuns
{
    /// <summary>AG-UI's own types, and what Microsoft.Extensions.AI puts into an update (a tool call's arguments, its result).</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(
            AGUIJsonUtilities.DefaultTypeInfoResolver,
            AIJsonUtilities.DefaultOptions.TypeInfoResolver),
    };

    public static async Task<IResult> RunAsync(
        string name,
        HttpRequest request,
        AgentConversations conversations,
        IDispatcher dispatcher,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        Ensure.That(request).IsNotNull();
        Ensure.That(conversations).IsNotNull();
        Ensure.That(dispatcher).IsNotNull();
        Ensure.That(loggers).IsNotNull();

        if (conversations.Find(name) is not { } conversation) return new AgentNotFound().ToProblem();

        RunAgentInput? input;
        try
        {
            input = await JsonSerializer.DeserializeAsync<RunAgentInput>(request.Body, Json, cancellationToken);
        }
        catch (JsonException)
        {
            return new AgentRunInvalid().ToProblem();
        }

        if (input is null || !HoldsNoNull(input)) return new AgentRunInvalid().ToProblem();

        // The bounds count every message the browser sent, those left out here included. They go before the confirmations
        // are verified, so that none of them stands between a turn's calls and their results.
        var arrived = input.Messages.Count;
        input.Messages = WithoutReasoningAndActivities(input.Messages);

        // A confirmation in resume is verified against the history before the model or any tool sees the run, and the
        // browser's declared tools are dropped, so the model reaches data only through the module's use cases.
        var verified = AgentConfirmations.Verify(input, request.HttpContext);
        if (verified is ApiError refused) return refused.ToProblem();
        if (verified is not ConfirmedRun confirmed)
        {
            throw new InvalidOperationException("A verified run holds its confirmed run or an error.");
        }

        var logger = loggers.CreateLogger(typeof(AgentRuns).FullName ?? nameof(AgentRuns));
        if (Conversation(confirmed.Input, logger) is not { } context) return new AgentRunInvalid().ToProblem();

        // The agent's own instructions are its module's: the browser's system and developer messages are not passed on.
        // A tool call an earlier run left unanswered gets a result saying it was interrupted, or that the user did not
        // confirm it, or the provider refuses the history.
        List<ChatMessage> sent = [.. context.Messages.Where(message => message.Role != ChatRole.System && message.Role.Value != "developer")];
        var messages = sent.WithInterruptedCallsAnswered(confirmed.Results);
        if (AgentRunLimits.Refusal(arrived, messages) is { } refusal) return refusal.ToProblem();

        var result = await dispatcher.QueryAsync(conversation.Start(messages, input.State), cancellationToken);
        return result switch
        {
            ApiError error => error.ToProblem(),
            IAsyncEnumerable<ChatResponseUpdate> updates => new AgentEvents(updates.AsAGUIEventStreamAsync(
                context,
                cancellationToken)),
        };
    }

    /// <summary>
    /// Whether the run has its messages, and every message, tool call and tool call's function it names: JSON may
    /// write <c>null</c> for any of them, AG-UI's types read it, and the confirmations and the conversion would then
    /// fail on it (#750), so such a run is refused before either looks at it.
    /// </summary>
    private static bool HoldsNoNull(RunAgentInput input) =>
        input.Messages is { } messages
        && messages.All(message => message switch
        {
            null => false,
            AGUIAssistantMessage { ToolCalls: { } calls } => calls.All(call => call?.Function is not null),
            _ => true,
        });

    /// <summary>
    /// The messages an agent can be sent. AG-UI's client keeps what a model streams as reasoning as a message and sends
    /// it back with the next question; the SDK reads it, but cannot convert it, nor a message about an activity.
    /// </summary>
    private static List<AGUIMessage> WithoutReasoningAndActivities(IEnumerable<AGUIMessage> messages) =>
        [.. messages.Where(message => message is not (AGUIReasoningMessage or AGUIActivityMessage))];

    /// <summary>
    /// The run as chat messages, or none for a run AG-UI's types read but cannot convert (#750): a message of a role
    /// with no chat role throws <see cref="InvalidOperationException"/>, media
    /// that does not decode <see cref="FormatException"/> (a link that does not parse,
    /// <see cref="UriFormatException"/>, is one), media without a media type <see cref="ArgumentException"/>, a
    /// source the library does not convert <see cref="NotSupportedException"/> and a tool call whose arguments are not
    /// JSON <see cref="JsonException"/>. Each is the caller's mistake, refused with one message; the exception's text
    /// never reaches the caller, and nothing the run holds reaches the model.
    /// </summary>
    private static ChatRequestContext? Conversation(
        RunAgentInput input,
        ILogger logger)
    {
        try
        {
            return input.ToChatRequestContext(Json);
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or FormatException
            or ArgumentException
            or NotSupportedException
            or JsonException)
        {
            var refused = exception.GetType();
            Unconvertible(logger, refused);

            return null;
        }
    }

    /// <summary>
    /// Which exception refused the run, at Debug, for whoever looks into a 400: only its type, since its message may
    /// quote what the caller sent.
    /// </summary>
    [LoggerMessage(EventId = 750, Level = LogLevel.Debug, Message = "Refused an agent run AG-UI could not convert: {ExceptionType}")]
    private static partial void Unconvertible(
        ILogger logger,
        Type exceptionType);
}
