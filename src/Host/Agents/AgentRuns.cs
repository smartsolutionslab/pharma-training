using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AGUI.Abstractions;
using AGUI.Server;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// One run of an agent for the agent panel. The endpoint only translates: AG-UI's input becomes the agent's query, sent
/// through the dispatcher like any other request, and the query's updates become AG-UI events. It never runs an agent.
/// </summary>
public static class AgentRuns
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
        CancellationToken cancellationToken)
    {
        Ensure.That(request).IsNotNull();
        Ensure.That(conversations).IsNotNull();
        Ensure.That(dispatcher).IsNotNull();

        if (conversations.Find(name) is not { } conversation)
        {
            return Problem("agents.not-found", $"There is no agent named '{name}'.", HttpStatusCode.NotFound);
        }

        RunAgentInput? input;
        try
        {
            input = await JsonSerializer.DeserializeAsync<RunAgentInput>(request.Body, Json, cancellationToken);
        }
        catch (JsonException exception)
        {
            return Problem(
                "agents.invalid-input",
                $"The body is not an AG-UI run: {exception.Message}",
                HttpStatusCode.BadRequest);
        }

        if (input is null)
        {
            return Problem("agents.invalid-input", "The body is not an AG-UI run.", HttpStatusCode.BadRequest);
        }

        // A confirmation in resume is verified against the history before the model or any tool sees the run, and the
        // browser's declared tools are dropped, so the model reaches data only through the module's use cases.
        var confirmed = AgentConfirmations.Verify(input, request.HttpContext);
        if (!confirmed.IsSuccess) return Problem(confirmed.Error.Code, confirmed.Error.Message, confirmed.Error.Status);

        // The agent's own instructions are its module's: the browser's system and developer messages are not passed on.
        // A tool call an earlier run left unanswered gets a result saying it was interrupted, or that the user did not
        // confirm it, or the provider refuses the history.
        var context = confirmed.Value.Input.ToChatRequestContext(Json);
        List<ChatMessage> sent = [.. context.Messages.Where(message => message.Role != ChatRole.System && message.Role.Value != "developer")];
        var messages = sent.WithInterruptedCallsAnswered(confirmed.Value.Results);
        if (AgentRunLimits.TooLarge(messages) is { HasValue: true } tooLarge)
        {
            return Problem(tooLarge.Value.Code, tooLarge.Value.Message, tooLarge.Value.Status);
        }

        var result = await dispatcher.QueryAsync(conversation.Start(messages, input.State), cancellationToken);
        if (!result.IsSuccess) return Problem(result.Error.Code, result.Error.Message, result.Error.Status);

        return new AgentEvents(result.Value.AsAGUIEventStreamAsync(context, cancellationToken));
    }

    /// <summary>The problem details every other endpoint answers an <c>ApiError</c> with: its status, its message and its code.</summary>
    private static ProblemHttpResult Problem(
        string code,
        string message,
        HttpStatusCode status) =>
        TypedResults.Problem(
            title: message,
            statusCode: (int)status,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
