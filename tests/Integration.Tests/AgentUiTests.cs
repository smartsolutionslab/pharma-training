using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The agent panel's endpoint, POST /agents/{name}, against the running application: the assistant's answer arrives as
/// AG-UI events, its text in several chunks, after a tool call its query ran through the dispatcher. The host answers
/// with its stand-in model, which the fixture switches on; no test calls a model.
/// </summary>
public class AgentUiTests(AspireFixture aspire)
{
    private const string Run = """
        {
          "threadId": "thread-1",
          "runId": "run-1",
          "state": {},
          "messages": [{ "id": "message-1", "role": "user", "content": "one two three" }],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    // The browser sends the whole conversation every turn: here the first turn, its tool call, the call's result and the
    // answer, then a new message.
    private const string SecondTurn = """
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
            { "id": "message-3", "role": "tool", "toolCallId": "call-1", "content": "3" },
            { "id": "message-4", "role": "assistant", "content": "The tool said: 3" },
            { "id": "message-5", "role": "user", "content": "four five" }
          ],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    [Fact]
    public async Task The_assistants_answer_streams_in_several_chunks_after_its_tool_ran_through_the_dispatcher()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");

        using var response = await PostAsync(caller, "/agents/assistant", Run, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/event-stream");
        var events = Events(await response.Content.ReadAsStringAsync(cancellationToken));
        Types(events).First().ShouldBe("RUN_STARTED");
        Types(events).Last().ShouldBe("RUN_FINISHED");

        // The stand-in model asks for the first tool it is offered, count_words, with the user's message; the dispatcher
        // sends the tool's query to its handler, which counts three words.
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START")["toolCallName"]!.GetValue<string>().ShouldBe("count_words");
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT")["content"]!.GetValue<string>().ShouldBe("3");

        List<string> chunks = [.. events.Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT").Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>())];
        chunks.Count.ShouldBeGreaterThan(1);
        string.Concat(chunks).ShouldBe("The tool said: 3");
    }

    [Fact]
    public async Task In_a_second_turn_the_tool_runs_again_for_the_new_message_and_the_answer_comes_from_that_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");

        using var response = await PostAsync(caller, "/agents/assistant", SecondTurn, cancellationToken);

        var stream = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, stream);
        var events = Events(stream);

        // The first turn's result belongs to the first message: the stand-in model asks for the tool again, which counts
        // the two words of the new message, and answers from that result alone.
        events.Count(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START").ShouldBe(1, stream);
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT")["content"]!.GetValue<string>().ShouldBe("2");
        List<string> chunks = [.. events.Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT").Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>())];
        chunks.Count.ShouldBeGreaterThan(1, stream);
        string.Concat(chunks).ShouldBe("The tool said: 2");
    }

    [Fact]
    public async Task A_caller_over_the_run_limit_gets_429_with_retry_after_while_another_is_served()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var visitor = await aspire.CreateHostClientAsync("visitor");

        // Only this test runs the agent as visitor, so the run's whole budget is theirs (AspireFixture.AgentRunLimit).
        for (var run = 1; run <= AspireFixture.AgentRunLimit; run++)
        {
            using var counted = await PostAsync(visitor, "/agents/assistant", Run, cancellationToken);
            counted.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                $"run {run} of {AspireFixture.AgentRunLimit} is within the limit");
        }

        using var refused = await PostAsync(visitor, "/agents/assistant", Run, cancellationToken);
        var body = await refused.Content.ReadAsStringAsync(cancellationToken);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests, body);
        refused.Headers.RetryAfter?.Delta.ShouldNotBeNull("Retry-After in seconds").ShouldBeGreaterThan(TimeSpan.Zero);
        body.ShouldContain("agents.limit-reached");

        using var developer = await aspire.CreateHostClientAsync("developer");
        using var served = await PostAsync(developer, "/agents/assistant", Run, cancellationToken);
        served.StatusCode.ShouldBe(HttpStatusCode.OK, "another user has a budget of their own");
    }

    [Fact]
    public async Task A_conversation_longer_than_the_bound_is_refused_before_the_model_sees_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");
        var messages = new JsonArray([.. Enumerable.Range(0, 101).Select(index => (JsonNode)new JsonObject
        {
            ["id"] = $"message-{index}",
            ["role"] = "user",
            ["content"] = "one two three",
        })]);
        var run = JsonNode.Parse(Run)!.AsObject();
        run["messages"] = messages;

        using var response = await PostAsync(caller, "/agents/assistant", run.ToJsonString(), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge, body);
        body.ShouldContain("agents.run-too-large");
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        using var anonymous = aspire.CreateHostClient();

        using var response = await PostAsync(
            anonymous,
            "/agents/assistant",
            Run,
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_agent_no_module_registers_is_not_found()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");

        using var response = await PostAsync(caller, "/agents/nobody", Run, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("agents.not-found");
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient caller,
        string path,
        string run,
        CancellationToken cancellationToken)
    {
        using var content = new StringContent(run, Encoding.UTF8, "application/json");
        return await caller.PostAsync(new Uri(path, UriKind.Relative), content, cancellationToken);
    }

    /// <summary>The events of a server-sent event stream, one per <c>data:</c> line.</summary>
    private static List<JsonObject> Events(string stream) =>
        [.. stream.Split('\n')
            .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
            .Select(line => JsonNode.Parse(line["data:".Length..])!.AsObject())];

    private static IEnumerable<string> Types(IEnumerable<JsonObject> events) => events.Select(Type);

    private static string Type(JsonObject agUiEvent) => agUiEvent["type"]!.GetValue<string>();
}
