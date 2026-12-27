using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The agent panel's endpoint, POST /agents/{name}, against the running application: the assistant's answer arrives as
/// AG-UI events, its text in several chunks, after a tool call its query ran through the dispatcher. The host answers
/// with its stand-in model, which the fixture switches on; no test calls a model. Since #616 T13 (D14) the assistant's
/// first tool is <c>search_course_content</c>, which the stand-in calls with the user's message as the question: its
/// result is Editorial's search through the edge, whatever passages the run's other tests have published.
/// </summary>
[Trait("Module", "Assistant")]
[Trait("Module", "Editorial")]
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
              "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "search_course_content", "arguments": "{\"question\":\"one two three\"}" } }]
            },
            { "id": "message-3", "role": "tool", "toolCallId": "call-1", "content": "{\"passages\":[]}" },
            { "id": "message-4", "role": "assistant", "content": "The tool said: {\"passages\":[]}" },
            { "id": "message-5", "role": "user", "content": "four five" }
          ],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    // AgentRunLimits.MaxBodyBytes: the most bytes of a run's body a service reads (#683).
    private const int RunBodyLimit = 131_072;

    [Fact]
    public async Task The_assistants_answer_streams_in_several_chunks_after_its_tool_ran_through_the_dispatcher()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");

        using var response = await PostAsync(caller, "/agents/assistant", Run, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("text/event-stream");
        var events = Events(body);
        Types(events).First().ShouldBe("RUN_STARTED");
        Types(events).Last().ShouldBe("RUN_FINISHED");

        // The stand-in model asks for the first tool it is offered, search_course_content, with the user's message as the
        // question; the dispatcher sends the tool's query to its handler, which searches Editorial's content, and the
        // answer is that result.
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START")["toolCallName"]!.GetValue<string>().ShouldBe("search_course_content");
        Arguments(events)["question"]!.GetValue<string>().ShouldBe("one two three");
        var result = SearchResult(events);

        List<string> chunks = [.. events.Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT").Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>())];
        chunks.Count.ShouldBeGreaterThan(1);
        Answered(string.Concat(chunks), result);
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

        // The first turn's result belongs to the first message: the stand-in model asks for the tool again, which searches
        // for the new message, and answers from that result alone.
        events.Count(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START").ShouldBe(1, stream);
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START")["toolCallName"]!.GetValue<string>().ShouldBe("search_course_content");
        Arguments(events)["question"]!.GetValue<string>().ShouldBe("four five");
        var result = SearchResult(events);
        List<string> chunks = [.. events.Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT").Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>())];
        chunks.Count.ShouldBeGreaterThan(1, stream);
        Answered(string.Concat(chunks), result);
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
        refused.Headers.RetryAfter.ShouldNotBeNull("Retry-After").Delta.ShouldNotBeNull("Retry-After in seconds").ShouldBeGreaterThan(TimeSpan.Zero);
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
    public async Task A_body_one_byte_over_the_runs_limit_is_refused_as_too_large_before_it_is_read()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // Only the body limit's tests run the agent as editor-c, so the budget the others count on is untouched
        // (AspireFixture.AgentRunLimit); each request counts one run.
        using var caller = await aspire.CreateHostClientAsync("editor-c");

        using var response = await PostAsync(caller, "/agents/assistant", Padded(RunBodyLimit + 1), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge, body);
        body.ShouldContain("agents.run-too-large");
    }

    [Fact]
    public async Task A_body_of_exactly_the_runs_limit_is_run()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("editor-c");

        using var response = await PostAsync(caller, "/agents/assistant", Padded(RunBodyLimit), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Content.Headers.ContentType.ShouldNotBeNull().MediaType.ShouldBe("text/event-stream");
    }

    /// <summary>
    /// #775: a run whose messages, a message, a tool call or its function is null is refused through the edge with the
    /// code of a run that is not a conversation, never a 500 and before the model sees it. Only these runs use
    /// editor-b, whom no other test runs an agent as, so four of the caller's budget (AspireFixture.AgentRunLimit) are
    /// theirs.
    /// </summary>
    [Theory]
    [InlineData("""null""")]
    [InlineData("""[null]""")]
    [InlineData("""[{ "id": "message-1", "role": "user", "content": "Find my courses." }, { "id": "message-2", "role": "assistant", "toolCalls": [null] }]""")]
    [InlineData("""[{ "id": "message-1", "role": "user", "content": "Find my courses." }, { "id": "message-2", "role": "assistant", "toolCalls": [{ "id": "call-1", "type": "function", "function": null }] }]""")]
    public async Task A_run_holding_a_null_is_refused_as_invalid_input(string messages)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("editor-b");
        var run = JsonNode.Parse(Run)!.AsObject();
        run["messages"] = JsonNode.Parse(messages);

        using var response = await PostAsync(caller, "/agents/assistant", run.ToJsonString(), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        body.ShouldContain("agents.invalid-input");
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

    /// <summary>
    /// The edge is an application: with its own token it reads a service's list of agents, and a module's route, which
    /// serves people, refuses it.
    /// </summary>
    [Fact]
    public async Task The_edges_own_token_reads_the_agents_and_is_refused_by_a_modules_route()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var edge = aspire.CreateHostClient();
        edge.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await EdgeTokenAsync(cancellationToken));

        using var agents = await edge.GetAsync(new Uri("/assistant/agents", UriKind.Relative), cancellationToken);
        using var words = await edge.GetAsync(
            new Uri("/assistant/words/count?text=one", UriKind.Relative),
            cancellationToken);

        agents.StatusCode.ShouldBe(HttpStatusCode.OK);
        words.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await words.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("assistant.identity-incomplete");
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

    [Fact]
    public async Task A_conversation_that_is_too_long_is_refused_with_its_code()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("developer");
        var run = JsonNode.Parse(Run)!.AsObject();
        var messages = run["messages"]!.AsArray();
        var message = messages[0]!;

        // Far more messages than AgentRunLimits takes, whose number a project may raise, in a body it still reads.
        while (messages.Count < 1_000)
        {
            messages.Add(message.DeepClone());
        }

        using var response = await PostAsync(caller, "/agents/assistant", run.ToJsonString(), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await response.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("agents.run-too-large");
    }

    /// <summary>A token as the edge mints it, with the settings the AppHost started it with.</summary>
    private async Task<string> EdgeTokenAsync(CancellationToken cancellationToken)
    {
        var notifications = aspire.App.ResourceNotifications;
        var edge = await notifications.WaitForResourceHealthyAsync("host", cancellationToken);
        var settings = edge.Snapshot.EnvironmentVariables
            .Where(variable => variable.Name.StartsWith("EdgeClient__", StringComparison.Ordinal))
            .ToDictionary(variable => variable.Name["EdgeClient__".Length..], variable => variable.Value ?? "");
        Dictionary<string, string> form = new(StringComparer.Ordinal)
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = settings["ClientId"],
            ["client_secret"] = settings["ClientSecret"],
        };
        if (settings.TryGetValue("Scope", out var scope))
        {
            form["scope"] = scope;
        }

        using var provider = new HttpClient();
        using var content = new FormUrlEncodedContent(form);
        using var response = await provider.PostAsync(new Uri(settings["TokenEndpoint"]), content, cancellationToken);
        response.EnsureSuccessStatusCode();
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
        return answer["access_token"]!.GetValue<string>();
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

    /// <summary>
    /// The first turn's run, padded in its <c>forwardedProps</c>, which no bound counts, so that its body is exactly that
    /// many bytes of UTF-8.
    /// </summary>
    private static string Padded(int bytes)
    {
        var run = JsonNode.Parse(Run)!.AsObject();
        run["forwardedProps"] = new JsonObject { ["padding"] = string.Empty };
        var padding = bytes - Encoding.UTF8.GetByteCount(run.ToJsonString());
        run["forwardedProps"] = new JsonObject { ["padding"] = new string('a', padding) };
        var padded = run.ToJsonString();
        Encoding.UTF8.GetByteCount(padded).ShouldBe(bytes);
        return padded;
    }

    /// <summary>The arguments of the run's one tool call, from its <c>TOOL_CALL_ARGS</c> deltas.</summary>
    private static JsonObject Arguments(IEnumerable<JsonObject> events) =>
        JsonNode.Parse(string.Concat(events
            .Where(agUiEvent => Type(agUiEvent) == "TOOL_CALL_ARGS")
            .Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>())))!.AsObject();

    /// <summary>The search tool's result: the course content Editorial found, an object holding its passages.</summary>
    private static JsonObject SearchResult(IEnumerable<JsonObject> events)
    {
        var content = events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT")["content"]!.GetValue<string>();
        var result = JsonNode.Parse(content).ShouldBeOfType<JsonObject>(content);
        result["passages"].ShouldBeOfType<JsonArray>(content);
        return result;
    }

    /// <summary>The stand-in's answer is <c>The tool said: </c> and the tool's result, as JSON.</summary>
    private static void Answered(
        string answer,
        JsonObject result)
    {
        answer.ShouldStartWith("The tool said: ");
        JsonNode.DeepEquals(JsonNode.Parse(answer["The tool said: ".Length..]), result).ShouldBeTrue(answer);
    }

    /// <summary>The events of a server-sent event stream, one per <c>data:</c> line.</summary>
    private static List<JsonObject> Events(string stream) =>
        [.. stream.Split('\n')
            .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
            .Select(line => JsonNode.Parse(line["data:".Length..])!.AsObject())];

    private static IEnumerable<string> Types(IEnumerable<JsonObject> events) => events.Select(Type);

    private static string Type(JsonObject agUiEvent) => agUiEvent["type"]!.GetValue<string>();
}
