using System.ClientModel;
using System.ClientModel.Primitives;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using OpenAI;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The panel sends the whole conversation with every run, and a run can end while the model has a tool call open (a
/// network drop, a refused run, a closed tab): the history then holds an assistant message with a tool call and no tool
/// message answering it. Followed from the panel's AG-UI input through the host, an agent as a module's handler runs it,
/// and the OpenAI adapter to the provider's wire, the next run must still send a history the provider accepts.
/// </summary>
public class AgentRunHistoryTests
{
    // The first turn ended after the model asked for count_words and before its result came back; then a new message.
    private const string AfterAnInterruptedToolCall = """
        {
          "threadId": "thread-1",
          "runId": "run-2",
          "state": {},
          "messages": [
            { "id": "message-1", "role": "user", "content": "one two three" },
            {
              "id": "message-2",
              "role": "assistant",
              "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "count_words", "arguments": "{\"text\":\"one two three\"}" } }]
            },
            { "id": "message-3", "role": "user", "content": "four five" }
          ],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    // Two calls in one message: the first came back, the second did not.
    private const string AfterOneOfTwoToolCallsWasInterrupted = """
        {
          "threadId": "thread-1",
          "runId": "run-2",
          "state": {},
          "messages": [
            { "id": "message-1", "role": "user", "content": "one two three" },
            {
              "id": "message-2",
              "role": "assistant",
              "toolCalls": [
                { "id": "call-1", "type": "function", "function": { "name": "count_words", "arguments": "{\"text\":\"one\"}" } },
                { "id": "call-2", "type": "function", "function": { "name": "count_words", "arguments": "{\"text\":\"two three\"}" } }
              ]
            },
            { "id": "message-3", "role": "tool", "toolCallId": "call-1", "content": "1" },
            { "id": "message-4", "role": "user", "content": "four five" }
          ],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    [Fact]
    public async Task Of_two_tool_calls_the_interrupted_one_is_answered_on_the_wire_and_the_other_keeps_its_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var wire = new ChatCompletionsContract("Two words.");

        var stream = await RunAsync(AfterOneOfTwoToolCallsWasInterrupted, wire, cancellationToken);

        var request = wire.Requests.ShouldHaveSingleItem();
        ChatCompletionsContract.Violations(request).ShouldBeEmpty(request.ToJsonString());
        List<string> toolMessages = [.. request["messages"]!.AsArray()
            .Where(message => message!["role"]!.GetValue<string>() == "tool")
            .Select(message => $"{message!["tool_call_id"]}: {message["content"]}")];
        toolMessages.Count.ShouldBe(2, request.ToJsonString());
        toolMessages[0].ShouldBe("call-1: 1");
        toolMessages[1].ShouldBe($"call-2: {InterruptedToolCalls.Result}");
        stream.ShouldContain("Two words.");
    }

    [Fact]
    public async Task A_run_after_an_interrupted_tool_call_sends_the_provider_a_history_it_accepts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var wire = new ChatCompletionsContract("Two words.");

        var stream = await RunAsync(AfterAnInterruptedToolCall, wire, cancellationToken);

        var request = wire.Requests.ShouldHaveSingleItem();
        ChatCompletionsContract.Violations(request).ShouldBeEmpty(request.ToJsonString());
        stream.ShouldContain("Two words.");
        stream.ShouldNotContain("RUN_ERROR");
    }

    /// <summary>One run through <see cref="AgentRuns"/>, whose query runs an agent on the OpenAI adapter over the wire; the events it streams.</summary>
    private static async Task<string> RunAsync(
        string run,
        ChatCompletionsContract wire,
        CancellationToken cancellationToken)
    {
        using var http = new HttpClient(wire, disposeHandler: false);
        var openAIClientOptions = new OpenAIClientOptions
        {
            Endpoint = new Uri("http://model.test/openai/v1/"),
            Transport = new HttpClientPipelineTransport(http),
            RetryPolicy = new ClientRetryPolicy(0),
        };
        using var model = new OpenAIClient(new ApiKeyCredential("not-a-key"), openAIClientOptions)
            .GetChatClient("gpt-5-mini")
            .AsIChatClient();
        var agent = model.AsAIAgent(instructions: "You help with the words of a text.", name: "assistant");

        IReadOnlyList<AgentConversation> registered =
        [
            new AgentConversation(
                "assistant",
                typeof(IAgentConversation),
                (messages, state) => { var query = Substitute.For<IAgentConversation>(); query.Messages.Returns(messages); query.State.Returns(state); return query; }),
        ];
        var conversations = AgentConversations.From(registered);
        var dispatcher = Substitute.For<IDispatcher>();
        dispatcher
            .QueryAsync(
                Arg.Any<IQuery<Result<IAsyncEnumerable<ChatResponseUpdate>, ApiError>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var query = (IAgentConversation)call.Arg<IQuery<Result<IAsyncEnumerable<ChatResponseUpdate>, ApiError>>>();
                var updates = agent.RunStreamingAsync(
                    query.Messages,
                    cancellationToken: cancellationToken).AsChatResponseUpdatesAsync();
                return Result<IAsyncEnumerable<ChatResponseUpdate>, ApiError>.Success(updates);
            });

        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(run));
        using var events = new MemoryStream();
        context.Response.Body = events;

        var result = await AgentRuns.RunAsync(
            "assistant",
            context.Request,
            conversations,
            dispatcher,
            NullLoggerFactory.Instance,
            cancellationToken);
        await result.ExecuteAsync(context);

        return Encoding.UTF8.GetString(events.ToArray());
    }
}
