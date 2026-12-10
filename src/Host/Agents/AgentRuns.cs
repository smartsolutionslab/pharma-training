using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AGUI.Abstractions;
using AGUI.Server;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Http.HttpResults;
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

        if (conversations.Find(name) is not { } conversation) return Problem(new AgentNotFound());

        RunAgentInput? input;
        try
        {
            input = await JsonSerializer.DeserializeAsync<RunAgentInput>(request.Body, Json, cancellationToken);
        }
        catch (JsonException)
        {
            return Problem(new AgentRunInvalid());
        }

        if (input is null || !HoldsNoNull(input)) return Problem(new AgentRunInvalid());

        // A confirmation in resume is verified against the history before the model or any tool sees the run, and the
        // browser's declared tools are dropped, so the model reaches data only through the module's use cases.
        var confirmed = AgentConfirmations.Verify(input, request.HttpContext);
        if (!confirmed.IsSuccess) return Problem(confirmed.Error);

        var logger = loggers.CreateLogger(typeof(AgentRuns).FullName ?? nameof(AgentRuns));
        var converted = Conversation(confirmed.Value.Input, logger);
        if (!converted.HasValue) return Problem(new AgentRunInvalid());

        // The agent's own instructions are its module's: the browser's system and developer messages are not passed on.
        // A tool call an earlier run left unanswered gets a result saying it was interrupted, or that the user did not
        // confirm it, or the provider refuses the history.
        var context = converted.Value;
        List<ChatMessage> sent = [.. context.Messages.Where(message => message.Role != ChatRole.System && message.Role.Value != "developer")];
        var messages = sent.WithInterruptedCallsAnswered(confirmed.Value.Results);
        if (AgentRunLimits.Refusal(messages) is { HasValue: true } refusal) return Problem(refusal.Value);

        var result = await dispatcher.QueryAsync(conversation.Start(messages, input.State), cancellationToken);
        if (!result.IsSuccess) return Problem(result.Error);

        return new AgentEvents(result.Value.AsAGUIEventStreamAsync(context, cancellationToken));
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
    /// The run as chat messages, or none for a run AG-UI's types read but cannot convert (#750): a message of a role
    /// with no chat role (<c>reasoning</c>, <c>activity</c>) throws <see cref="InvalidOperationException"/>, media
    /// that does not decode <see cref="FormatException"/> (a link that does not parse,
    /// <see cref="UriFormatException"/>, is one), media without a media type <see cref="ArgumentException"/>, a
    /// source the library does not convert <see cref="NotSupportedException"/> and a tool call whose arguments are not
    /// JSON <see cref="JsonException"/>. Each is the caller's mistake, refused with one message; the exception's text
    /// never reaches the caller, and nothing the run holds reaches the model.
    /// </summary>
    private static Option<ChatRequestContext> Conversation(
        RunAgentInput input,
        ILogger logger)
    {
        try
        {
            return Option<ChatRequestContext>.Some(input.ToChatRequestContext(Json));
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or FormatException
            or ArgumentException
            or NotSupportedException
            or JsonException)
        {
            var refused = exception.GetType();
            Unconvertible(logger, refused);

            return Option<ChatRequestContext>.None;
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

    /// <summary>The problem details every other endpoint answers an <c>ApiError</c> with: its status, its message and its code.</summary>
    private static ProblemHttpResult Problem(ApiError error) =>
        TypedResults.Problem(
            title: error.Message,
            statusCode: (int)error.Status,
            extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
