using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using AGUI.Abstractions;
using AGUI.Server;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Host.Agents;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The host verifies a confirmation before anything reaches the dispatcher (#616, D18 step 4): an approval is read from
/// the run's <c>resume</c> alone, only for a call the history's last assistant turn left open, with the same name and
/// equal arguments; anything else refuses the run. What it passes on has no browser tools, no approved call in the
/// history (the function-invoking client re-creates it from the approval), and a result for every cancelled call.
/// The tests work over the panel's AG-UI input, as <see cref="AgentRunHistoryTests"/> works over histories.
/// </summary>
public class AgentConfirmationsTests
{
    private const string NotConfirmed = "Not confirmed: the user did not confirm this call, so nothing was sent.";

    // The model called record_words, and the run ended with an interrupt for the call; no tool message answers it.
    private const string OneOpenCall = """
        [
          { "id": "message-1", "role": "user", "content": "Record one two three, twice." },
          {
            "id": "message-2",
            "role": "assistant",
            "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "record_words", "arguments": "{\"text\":\"one two three\",\"times\":2}" } }]
          }
        ]
        """;

    // The same, then the user wrote something else instead of answering the confirmation.
    private const string OneOpenCallThenAnotherMessage = """
        [
          { "id": "message-1", "role": "user", "content": "Record one two three, twice." },
          {
            "id": "message-2",
            "role": "assistant",
            "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "record_words", "arguments": "{\"text\":\"one two three\",\"times\":2}" } }]
          },
          { "id": "message-3", "role": "user", "content": "No, count them instead." }
        ]
        """;

    // The model called record_words twice in one turn: both calls are open.
    private const string TwoOpenCalls = """
        [
          { "id": "message-1", "role": "user", "content": "Record one two three, twice, and four five once." },
          {
            "id": "message-2",
            "role": "assistant",
            "toolCalls": [
              { "id": "call-1", "type": "function", "function": { "name": "record_words", "arguments": "{\"text\":\"one two three\",\"times\":2}" } },
              { "id": "call-2", "type": "function", "function": { "name": "record_words", "arguments": "{\"text\":\"four five\",\"times\":1}" } }
            ]
          }
        ]
        """;

    private const string TheCallsArguments = """{ "text": "one two three", "times": 2 }""";

    private const string BrowserTools = """
        [{ "name": "record_words", "description": "The browser's own tool.", "parameters": { "type": "object" } }]
        """;

    /// <summary>AG-UI's own types, and what Microsoft.Extensions.AI puts into a message, as the host reads.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(
            AGUIJsonUtilities.DefaultTypeInfoResolver,
            AIJsonUtilities.DefaultOptions.TypeInfoResolver),
    };

    public static TheoryData<string> MismatchedApprovals { get; } =
    [
        Approval(true, "call-1", "count_words", TheCallsArguments),
        Approval(true, "call-1", "record_words", """{ "text": "one two", "times": 2 }"""),
        Approval(true, "call-1", "record_words", """{ "text": "one two three" }"""),
        Approval(
            true,
            "call-1",
            "record_words",
            """{ "text": "one two three", "times": 2, "notify": true }"""),
    ];

    public static TheoryData<string> EqualApprovals { get; } =
    [
        Approval(true, "call-1", "record_words", """{ "times": 2, "text": "one two three" }"""),
        Approval(true, "call-1", "record_words", """{ "text": "one two three", "times": 2.0 }"""),
    ];

    /// <summary>Declines of the open call whose name or arguments differ from it: a decline runs nothing.</summary>
    public static TheoryData<string> MismatchedDeclines { get; } =
    [
        Approval(false, "call-1", "count_words", TheCallsArguments),
        Approval(false, "call-1", "record_words", """{ "text": "one two", "times": 2 }"""),
        Approval(false, "call-1", "record_words", """{ "text": "one two three" }"""),
        Approval(false, "call-1", "record_words", "{}"),
    ];

    /// <summary>Declines that are no well-formed tool approval of an open call.</summary>
    public static TheoryData<string> MalformedDeclines { get; } =
    [
        Approval(false, "call-9", "record_words", TheCallsArguments),
        """{ "interruptId": "approval-call-1", "status": "resolved", "payload": { "approved": false } }""",
        """{ "interruptId": "approval-call-1", "status": "resolved", "payload": { "approved": false, "toolCall": { "name": "record_words", "arguments": {} } } }""",
        """{ "interruptId": "approval-call-1", "status": "resolved", "payload": { "approved": false, "toolCall": { "callId": "call-1", "name": "record_words", "arguments": "{}" } } }""",
        """{ "interruptId": "approval-call-1", "status": "resolved", "payload": { "approved": false, "toolCall": { "callId": "call-1", "arguments": {} } } }""",
    ];

    public static TheoryData<string, string> InvalidResumes { get; } = new()
    {
        // An entry for no open call.
        { OneOpenCall, $"[{Approval(true)}, {Approval(true, "call-9", "record_words", TheCallsArguments)}]" },

        // Two entries for one call.
        { OneOpenCall, $"[{Approval(true)}, {Cancelled("call-1")}]" },
        { OneOpenCall, $"[{Approval(true)}, {Approval(false)}]" },

        // An open call no entry answers.
        { TwoOpenCalls, $"[{Approval(true)}]" },

        // A payload of another shape.
        { OneOpenCall, """[{ "interruptId": "approval-1", "status": "resolved", "payload": { "answer": "yes" } }]""" },
        {
            OneOpenCall,
            """[{ "interruptId": "approval-1", "status": "resolved", "payload": { "approved": "yes", "toolCall": { "callId": "call-1", "name": "record_words", "arguments": { "text": "one two three", "times": 2 } } } }]"""
        },
        {
            OneOpenCall,
            """[{ "interruptId": "approval-1", "status": "resolved", "payload": { "approved": true, "toolCall": { "callId": "call-1", "name": "record_words", "arguments": "{\"text\":\"one two three\",\"times\":2}" } } }]"""
        },
    };

    [Fact]
    public void An_approval_of_the_open_call_passes_on_the_history_without_the_call_and_keeps_the_approval_in_resume()
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{Approval(true)}]"), context);

        var confirmed = verified.Value.ShouldBeOfType<ConfirmedRun>();
        var passed = PassedOn(confirmed.Input);
        MessageIds(passed).ShouldBe(["message-1"]);
        CallIds(passed).ShouldBeEmpty();
        var entry = Resume(passed).ShouldHaveSingleItem().ShouldNotBeNull();
        entry["status"]!.GetValue<string>().ShouldBe("resolved");
        entry["payload"]!["approved"]!.GetValue<bool>().ShouldBeTrue();
        entry["payload"]!["toolCall"]!["callId"]!.GetValue<string>().ShouldBe("call-1");
        var history = History(confirmed.Input, confirmed.Results);
        history.SelectMany(message => message.Contents).OfType<FunctionCallContent>().ShouldBeEmpty();
        var approval = history
            .SelectMany(message => message.Contents)
            .OfType<ToolApprovalResponseContent>()
            .ShouldHaveSingleItem();
        approval.Approved.ShouldBeTrue();
        approval.ToolCall.ShouldBeOfType<FunctionCallContent>().CallId.ShouldBe("call-1");
        context.Items.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task An_approved_call_the_host_verified_is_sent_once_and_the_model_gets_its_result()
    {
        using var model = new FakeChatClient("Recorded.");
        var handler = new RecordWordsHandler();

        var (statusCode, body) = await RunAsync(Input(OneOpenCall, $"[{Approval(true)}]"), model, handler);

        statusCode.ShouldBe(StatusCodes.Status200OK, body);
        IReadOnlyList<RecordWords> expected = [new RecordWords("one two three", 2)];
        handler.Received.ShouldBe(expected);
        var asked = model.Requests.ShouldHaveSingleItem();
        var result = asked
            .SelectMany(message => message.Contents)
            .OfType<FunctionResultContent>()
            .ShouldHaveSingleItem();
        result.CallId.ShouldBe("call-1");
        body.ShouldContain("Recorded.");
    }

    [Fact]
    public void A_declined_call_passes_on_its_answer_without_being_confirmed()
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{Approval(false)}]"), context);

        var confirmed = verified.Value.ShouldBeOfType<ConfirmedRun>();
        var passed = PassedOn(confirmed.Input);
        CallIds(passed).ShouldBeEmpty();
        var entry = Resume(passed).ShouldHaveSingleItem().ShouldNotBeNull();
        entry["payload"]!["approved"]!.GetValue<bool>().ShouldBeFalse();
        context.Items.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(MismatchedApprovals))]
    public void An_approval_whose_name_or_arguments_differ_from_the_open_call_is_refused_as_a_mismatch(string approval)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{approval}]"), context);

        var error = verified.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull();
        error.Code.ShouldBe("agents.confirmation-mismatch");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        context.Items.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(MismatchedDeclines))]
    public void A_decline_whose_name_or_arguments_differ_from_the_open_call_passes_and_confirms_nothing(string decline)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{decline}]"), context);

        verified.Value.ShouldBeOfType<ConfirmedRun>("a decline runs nothing, so after a mismatch the user can still decline");
        context.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_decline_after_a_mismatch_reaches_the_model_and_never_the_command()
    {
        using var model = new FakeChatClient("Not recorded.");
        var handler = new RecordWordsHandler();
        var decline = Approval(false, "call-1", "record_words", """{ "text": "one two", "times": 2 }""");

        var (statusCode, body) = await RunAsync(Input(OneOpenCall, $"[{decline}]"), model, handler);

        statusCode.ShouldBe(StatusCodes.Status200OK, body);
        handler.Received.ShouldBeEmpty();
        model.Requests.ShouldHaveSingleItem();
    }

    [Theory]
    [MemberData(nameof(MalformedDeclines))]
    public void A_decline_without_a_well_formed_tool_call_naming_an_open_call_is_refused_as_invalid(string decline)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{decline}]"), context);

        var error = verified.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull();
        error.Code.ShouldBe("agents.invalid-confirmation");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        context.Items.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(EqualApprovals))]
    public void An_approval_whose_arguments_are_equal_as_json_values_passes(string approval)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{approval}]"), context);

        verified.Value.ShouldBeOfType<ConfirmedRun>();
        context.Items.ShouldNotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(InvalidResumes))]
    public void A_resume_that_does_not_answer_each_open_call_once_as_a_tool_approval_is_refused_as_invalid(
        string messages,
        string resume)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(messages, resume), context);

        var error = verified.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull();
        error.Code.ShouldBe("agents.invalid-confirmation");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        context.Items.ShouldBeEmpty();
    }

    /// <summary>A cancellation that names no call is content the host does not take (docs/adr/0059).</summary>
    [Theory]
    [InlineData("""{ "interruptId": "approval-1", "status": "cancelled" }""")]
    [InlineData("""{ "interruptId": "approval-1", "status": "cancelled", "metadata": { "toolCallId": "" } }""")]
    public void A_cancellation_that_names_no_call_is_refused_as_unsupported_content(string entry)
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCall, $"[{entry}]"), context);

        var error = verified.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull();
        error.Code.ShouldBe("agents.unsupported-content");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        context.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_confirmation_reaches_neither_the_model_nor_the_command()
    {
        using var model = new FakeChatClient("Recorded.");
        var handler = new RecordWordsHandler();
        var approval = Approval(true, "call-1", "record_words", """{ "text": "one two", "times": 2 }""");

        var (statusCode, body) = await RunAsync(Input(OneOpenCall, $"[{approval}]"), model, handler);

        statusCode.ShouldBe(StatusCodes.Status409Conflict);
        body.ShouldContain("agents.confirmation-mismatch");
        model.Requests.ShouldBeEmpty();
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approved_call_over_the_runs_character_limit_reaches_neither_the_model_nor_the_command()
    {
        using var model = new FakeChatClient("Recorded.");
        var handler = new RecordWordsHandler();
        var text = new string('x', AgentRunLimits.MaxCharacters + 1);
        var arguments = JsonSerializer.Serialize(new { text, times = 2 });
        var history = $$"""
            [
              { "id": "message-1", "role": "user", "content": "Record these words, twice." },
              {
                "id": "message-2",
                "role": "assistant",
                "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "record_words", "arguments": {{JsonSerializer.Serialize(arguments)}} } }]
              }
            ]
            """;
        var approval = Approval(true, "call-1", "record_words", arguments);

        var (statusCode, body) = await RunAsync(Input(history, $"[{approval}]"), model, handler);

        statusCode.ShouldBe(StatusCodes.Status413RequestEntityTooLarge, body);
        body.ShouldContain("agents.run-too-large");
        model.Requests.ShouldBeEmpty();
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public void A_cancelled_call_is_answered_not_confirmed_in_its_place_and_is_not_passed_on_in_resume()
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(
            Input(OneOpenCallThenAnotherMessage, $"[{Cancelled("call-1")}]"),
            context);

        var confirmed = verified.Value.ShouldBeOfType<ConfirmedRun>();
        var passed = PassedOn(confirmed.Input);
        MessageIds(passed).ShouldBe(["message-1", "message-2", "message-3"]);
        CallIds(passed).ShouldBe(["call-1"]);
        Resume(passed).ShouldBeEmpty();
        var history = History(confirmed.Input, confirmed.Results);
        history.Count.ShouldBe(4);
        history[1].Contents.OfType<FunctionCallContent>().ShouldHaveSingleItem().CallId.ShouldBe("call-1");
        history[2].Role.ShouldBe(ChatRole.Tool);
        var answer = history[2].Contents.OfType<FunctionResultContent>().ShouldHaveSingleItem();
        answer.CallId.ShouldBe("call-1");
        answer.Result.ShouldBe(NotConfirmed);
        history[3].Text.ShouldBe("No, count them instead.");
        context.Items.ShouldBeEmpty();
    }

    [Fact]
    public void A_run_without_resume_still_answers_an_open_call_as_interrupted()
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(Input(OneOpenCallThenAnotherMessage), context);

        var confirmed = verified.Value.ShouldBeOfType<ConfirmedRun>();
        var passed = PassedOn(confirmed.Input);
        MessageIds(passed).ShouldBe(["message-1", "message-2", "message-3"]);
        var history = History(confirmed.Input, confirmed.Results);
        history.Count.ShouldBe(4);
        var answer = history[2].Contents.OfType<FunctionResultContent>().ShouldHaveSingleItem();
        answer.CallId.ShouldBe("call-1");
        answer.Result.ShouldBe(InterruptedToolCalls.Result);
        context.Items.ShouldBeEmpty();
    }

    [Fact]
    public void The_browsers_declared_tools_are_not_passed_on()
    {
        var context = new DefaultHttpContext();

        var verified = AgentConfirmations.Verify(
            Input(OneOpenCall, $"[{Approval(true)}]", BrowserTools),
            context);

        var confirmed = verified.Value.ShouldBeOfType<ConfirmedRun>();
        var tools = PassedOn(confirmed.Input)["tools"] as JsonArray ?? [];
        tools.ShouldBeEmpty();
    }

    /// <summary>The panel's answer to a call's interrupt: a tool approval, as buildResumeArray writes it.</summary>
    private static string Approval(bool approved) => Approval(
        approved,
        "call-1",
        "record_words",
        TheCallsArguments);

    private static string Approval(
        bool approved,
        string callId,
        string name,
        string arguments) =>
        $$"""
        { "interruptId": "approval-{{callId}}", "status": "resolved", "payload": { "approved": {{(approved ? "true" : "false")}}, "toolCall": { "callId": "{{callId}}", "name": "{{name}}", "arguments": {{arguments}} } } }
        """;

    /// <summary>The panel's answer to a pending interrupt when the user writes something else instead.</summary>
    private static string Cancelled(string callId) =>
        $$"""
        { "interruptId": "approval-{{callId}}", "status": "cancelled", "metadata": { "toolCallId": "{{callId}}" } }
        """;

    /// <summary>A run of the panel with these messages, and the resume entries and declared tools given.</summary>
    private static RunAgentInput Input(
        string messages,
        string? resume = null,
        string tools = "[]")
    {
        var resumed = resume is null ? string.Empty : $", \"resume\": {resume}";
        var run = $$"""
            {
              "threadId": "thread-1",
              "runId": "run-2",
              "state": {},
              "messages": {{messages}},
              "tools": {{tools}},
              "context": [],
              "forwardedProps": {}{{resumed}}
            }
            """;
        return JsonSerializer.Deserialize<RunAgentInput>(run, Json).ShouldNotBeNull();
    }

    /// <summary>The input the host passes on, as JSON, so the tests read it as the panel wrote it.</summary>
    private static JsonObject PassedOn(RunAgentInput input) =>
        JsonSerializer.SerializeToNode(input, Json).ShouldNotBeNull().AsObject();

    private static List<string> MessageIds(JsonObject input) =>
        [.. input["messages"]!.AsArray().Select(message => message!["id"]!.GetValue<string>())];

    private static List<string> CallIds(JsonObject input) =>
        [.. input["messages"]!.AsArray()
            .SelectMany(message => message!["toolCalls"] as JsonArray ?? [])
            .Select(call => call!["id"]!.GetValue<string>())];

    private static JsonArray Resume(JsonObject input) => input["resume"] as JsonArray ?? [];

    /// <summary>The history the agent gets from what the host passes on, as the host builds it.</summary>
    private static List<ChatMessage> History(
        RunAgentInput input,
        IReadOnlyDictionary<string, string> results)
    {
        List<ChatMessage> messages = [.. input.ToChatRequestContext(Json).Messages];
        return messages.WithInterruptedCallsAnswered(results);
    }

    /// <summary>
    /// One run through <see cref="AgentRuns"/>, inside an HTTP request whose endpoint sends
    /// <see cref="RecordWords"/> to anyone, with an agent that holds record_words as a confirmed command: its status
    /// and the body it answered.
    /// </summary>
    private static async Task<(int StatusCode, string Body)> RunAsync(
        RunAgentInput input,
        FakeChatClient model,
        RecordWordsHandler handler)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var endpoint = new RouteEndpointBuilder(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("/records"),
            0)
        {
            DisplayName = nameof(RecordWords),
        };
        endpoint.Metadata.Add(new SendsRequest(typeof(RecordWords)));
        endpoint.Metadata.Add(new AllowAnonymousAttribute());
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<EndpointDataSource>(new DefaultEndpointDataSource(endpoint.Build()))
            .AddSingleton<ICommandHandler<RecordWords, Result<int>>>(handler)
            .BuildServiceProvider();
        var tool = DispatcherTool.ForConfirmedCommand<RecordWords>(
            new Dispatcher(services.GetRequiredService),
            "Records the words of a text.");
        var chatClientAgentOptions = new ChatClientAgentOptions
        {
            Name = "assistant",
            DisableApprovalResponseBinding = true,
            ChatOptions = new() { Instructions = "You record the words of a text.", Tools = [tool] },
        };
        var agent = model.AsAIAgent(chatClientAgentOptions);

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
                Arg.Any<IQuery<Result<IAsyncEnumerable<ChatResponseUpdate>>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var query = (IAgentConversation)call
                    .Arg<IQuery<Result<IAsyncEnumerable<ChatResponseUpdate>>>>();
                var updates = agent.RunStreamingAsync(
                    query.Messages,
                    cancellationToken: cancellationToken).AsChatResponseUpdatesAsync();
                return new Result<IAsyncEnumerable<ChatResponseUpdate>>(updates);
            });

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input, Json)));
        using var events = new MemoryStream();
        context.Response.Body = events;
        var accessor = new HttpContextAccessor { HttpContext = context };
        try
        {
            var result = await AgentRuns.RunAsync(
                "assistant",
                context.Request,
                conversations,
                dispatcher,
                NullLoggerFactory.Instance,
                cancellationToken);
            await result.ExecuteAsync(context);
        }
        finally
        {
            accessor.HttpContext = null;
        }

        return (context.Response.StatusCode, Encoding.UTF8.GetString(events.ToArray()));
    }
}
