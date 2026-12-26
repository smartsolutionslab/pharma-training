using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The wire under the OpenAI adapter in a test: it keeps every chat-completions request the adapter sends, and answers it
/// as the provider's contract does. A history with an assistant message whose <c>tool_calls</c> are not each followed by a
/// <c>tool</c> message for their <c>tool_call_id</c> gets the provider's 400; any other request gets one streamed answer.
/// It never reaches a model.
/// </summary>
public sealed class ChatCompletionsContract(string answer) : HttpMessageHandler
{
    private readonly List<JsonObject> requests = [];

    /// <summary>The body of every request, in the order they came.</summary>
    public IReadOnlyList<JsonObject> Requests => requests;

    /// <summary>
    /// What the provider refuses in a request's messages: one line per tool call no tool message answers, in the
    /// provider's words; empty when the request keeps the contract.
    /// </summary>
    public static IReadOnlyList<string> Violations(JsonObject request)
    {
        Ensure.That(request).IsNotNull();

        List<string> violations = [];
        var messages = request["messages"]?.AsArray() ?? [];
        for (var index = 0; index < messages.Count; index++)
        {
            if (messages[index]?["tool_calls"] is not JsonArray calls) continue;

            HashSet<string> answered = [.. messages
                .Skip(index + 1)
                .TakeWhile(message => message?["role"]?.GetValue<string>() == "tool")
                .Select(message => message?["tool_call_id"]?.GetValue<string>())
                .OfType<string>()];
            foreach (var id in calls.Select(call => call?["id"]?.GetValue<string>()).OfType<string>().Where(id => !answered.Contains(id)))
            {
                violations.Add($"An assistant message with 'tool_calls' must be followed by tool messages responding to each 'tool_call_id'. The following tool_call_ids did not have response messages: {id}");
            }
        }

        return violations;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Ensure.That(request).IsNotNull();

        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
        requests.Add(body);

        if (Violations(body) is [var violation, ..])
        {
            var error = new JsonObject
            {
                ["error"] = new JsonObject
                {
                    ["message"] = violation,
                    ["type"] = "invalid_request_error",
                    ["param"] = "messages",
                    ["code"] = null,
                },
            };
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(error.ToJsonString(), Encoding.UTF8, "application/json"),
            };
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Stream(answer), Encoding.UTF8, "text/event-stream"),
        };
    }

    /// <summary>The answer as the provider streams it: one chunk with the text, one that ends it, then <c>[DONE]</c>.</summary>
    private static string Stream(string text)
    {
        var json = new JsonObject
        {
            ["index"] = 0,
            ["delta"] = new JsonObject { ["role"] = "assistant", ["content"] = text },
            ["finish_reason"] = null,
        };
        var content = new JsonObject
        {
            ["id"] = "chatcmpl-1",
            ["object"] = "chat.completion.chunk",
            ["created"] = 0,
            ["model"] = "gpt-5-mini",
            ["choices"] = new JsonArray(json),
        };
        var otherJson = new JsonObject
        {
            ["index"] = 0,
            ["delta"] = new JsonObject(),
            ["finish_reason"] = "stop",
        };
        var end = new JsonObject
        {
            ["id"] = "chatcmpl-1",
            ["object"] = "chat.completion.chunk",
            ["created"] = 0,
            ["model"] = "gpt-5-mini",
            ["choices"] = new JsonArray(otherJson),
        };
        return $"data: {content.ToJsonString()}\n\ndata: {end.ToJsonString()}\n\ndata: [DONE]\n\n";
    }
}
