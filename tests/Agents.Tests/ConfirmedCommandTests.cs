using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Agents.AI;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>
/// A command is a tool only behind a confirmation (#616, D17): <c>DispatcherTool.ForConfirmedCommand</c> makes it a
/// tool the function-invoking client never runs without an approval, and even an approved call is sent only when the
/// host confirmed that exact call, name and arguments, in this HTTP request (<c>ConfirmedToolCalls</c>), once.
/// The model is <see cref="ToolCallingChatClient"/> under a real <c>ChatClientAgent</c>; no test calls a real model.
/// </summary>
public sealed class ConfirmedCommandTests
{
    private const string Question = "Record the words 'one two three'.";

    private const string CallId = "call-1";

    private const string ToolName = "record_words";

    [Fact]
    public void A_confirmed_command_is_a_tool_that_requires_approval_named_after_the_command_without_its_acting_person()
    {
        var tool = Tool(new RecordWordsHandler());

        tool.ShouldBeAssignableTo<ApprovalRequiredAIFunction>();
        tool.Name.ShouldBe(ToolName);
        tool.Description.ShouldBe("Records the words of a text.");
        tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ShouldBe(["text"]);
        tool.JsonSchema.GetProperty("properties").GetProperty("text").GetProperty("type").GetString().ShouldBe("string");
        tool.JsonSchema.GetProperty("required").EnumerateArray().Select(name => name.GetString()).ShouldBe(["text"]);
    }

    [Fact]
    public async Task A_run_whose_model_calls_the_command_ends_with_an_approval_request_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();

        var response = await AskAsync(Agent(model, handler));

        var request = ApprovalRequest(response);
        var call = request.ToolCall.ShouldBeOfType<FunctionCallContent>();
        call.CallId.ShouldBe(CallId);
        call.Name.ShouldBe(ToolName);
        call.Arguments.ShouldNotBeNull()["text"].ShouldNotBeNull().ToString().ShouldBe("one two three");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approved_call_the_host_confirmed_is_sent_once_for_the_caller_and_the_model_gets_its_result()
    {
        var subject = Guid.CreateVersion7();
        using var caller = Caller(subject);
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, Arguments("one two three"));

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        answer.Text.ShouldBe("The tool said: 3");
        IReadOnlyList<RecordWords> expected = [new RecordWords("one two three", subject)];
        handler.Received.ShouldBe(expected);
    }

    [Fact]
    public async Task An_approved_call_with_a_key_the_request_does_not_have_is_refused_naming_it_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        var arguments = new Dictionary<string, object?> { ["text"] = "one two three", ["unknown"] = "four" };
        using var model = Model(arguments);
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, JsonSerializer.SerializeToElement(arguments));

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        handler.Received.ShouldBeEmpty("the confirmation showed a key that would not bind");
        answer.Text.ShouldStartWith("The tool said: Refused: ");
        answer.Text.ShouldContain("unknown", Case.Sensitive);
    }

    [Fact]
    public async Task An_approved_call_with_two_keys_that_differ_only_in_case_is_refused_naming_them_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        var arguments = new Dictionary<string, object?> { ["text"] = "one two three", ["Text"] = "four" };
        using var model = Model(arguments);
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, JsonSerializer.SerializeToElement(arguments));

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        handler.Received.ShouldBeEmpty("the confirmation showed both, but only one would bind");
        answer.Text.ShouldStartWith("The tool said: Refused: ");
        answer.Text.ShouldContain("text", Case.Sensitive);
        answer.Text.ShouldContain("Text", Case.Sensitive);
    }

    [Fact]
    public async Task An_approved_call_the_host_did_not_confirm_is_refused_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        answer.Text.ShouldStartWith("The tool said: Refused: RecordWords");
        answer.Text.ShouldContain("confirmed");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approved_call_the_host_confirmed_with_other_arguments_is_refused_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, Arguments("one two"));

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        answer.Text.ShouldStartWith("The tool said: Refused: RecordWords");
        answer.Text.ShouldContain("confirmed");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approved_call_the_host_confirmed_under_another_name_is_refused_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, "count_words", Arguments("one two three"));

        var answer = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        answer.Text.ShouldStartWith("The tool said: Refused: RecordWords");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_confirmation_used_once_does_not_send_the_command_a_second_time()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, Arguments("one two three"));
        await agent.RunAsync(Approved(first, approved: true), cancellationToken: TestContext.Current.CancellationToken);

        var again = await agent.RunAsync(
            Approved(first, approved: true),
            cancellationToken: TestContext.Current.CancellationToken);

        again.Text.ShouldStartWith("The tool said: Refused: RecordWords");
        handler.Received.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_declined_call_sends_nothing_and_the_model_gets_the_rejection()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        using var model = Model();
        var agent = Agent(model, handler);
        var first = await AskAsync(agent);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, Arguments("one two three"));

        var answer = await agent.RunAsync(
            Approved(first, approved: false),
            cancellationToken: TestContext.Current.CancellationToken);

        answer.Text.ShouldStartWith("The tool said: Tool call invocation rejected.");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_confirmed_command_invoked_outside_an_approved_call_is_refused_and_sends_nothing()
    {
        using var caller = Caller();
        var handler = new RecordWordsHandler();
        var tool = Tool(handler);
        ConfirmedToolCalls.Confirm(CurrentRequest(), CallId, ToolName, Arguments("one two three"));

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "one two three" }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        answer.ShouldNotBeNull().ToString().ShouldNotBeNull().ShouldStartWith("Refused: RecordWords");
        handler.Received.ShouldBeEmpty();
    }

    [Fact]
    public void A_command_made_a_tool_without_a_confirmation_is_refused_naming_the_confirmed_way()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.For<RecordWords>(
            Dispatcher(new RecordWordsHandler()),
            "Records the words of a text."));

        refused.Message.ShouldContain("RecordWords is a command");
        refused.Message.ShouldContain("DispatcherTool.ForConfirmedCommand");
        refused.Message.ShouldContain("docs/adr/0059");
    }

    [Fact]
    public void A_query_cannot_become_a_confirmed_command()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.ForConfirmedCommand<CountWords>(
            Dispatcher(new RecordWordsHandler()),
            "Counts the words of a text."));

        refused.Message.ShouldContain("CountWords is a query");
        refused.Message.ShouldContain("needs no confirmation");
    }

    [Fact]
    public void The_problems_of_a_confirmed_command_are_those_of_a_tool_except_that_it_must_be_a_command()
    {
        DispatcherTool.ConfirmedCommandProblems(typeof(RecordWords)).ShouldBeEmpty();
        DispatcherTool.ConfirmedCommandProblems(typeof(CountWords)).ShouldHaveSingleItem().ShouldContain("needs no confirmation");
        DispatcherTool.ConfirmedCommandProblems(typeof(NothingToCount)).ShouldHaveSingleItem().ShouldContain("is not a command or a query");
        DispatcherTool.ConfirmedCommandProblems(typeof(ReadAsText)).ShouldContain(problem => problem.Contains(
            "has the acting person ReadBy",
            StringComparison.Ordinal));
    }

    /// <summary>The first run: the user asks, and the model calls the command's tool.</summary>
    private static Task<AgentResponse> AskAsync(AIAgent agent)
    {
        IEnumerable<ChatMessage> messages = [new ChatMessage(ChatRole.User, Question)];

        return agent.RunAsync(messages, cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>The approval request the run ended with: exactly one.</summary>
    private static ToolApprovalRequestContent ApprovalRequest(AgentResponse response) =>
        response.Messages.SelectMany(message => message.Contents).OfType<ToolApprovalRequestContent>().ShouldHaveSingleItem();

    /// <summary>
    /// The first run's conversation, then the user's answer to its approval request, built afresh for every run as the
    /// host rebuilds it from the AG-UI history: the function-invoking client marks a call it handled as informational
    /// only, so a replay that reused the first run's objects would offer the model no call to approve.
    /// </summary>
    private static List<ChatMessage> Approved(
        AgentResponse first,
        bool approved)
    {
        var request = ApprovalRequest(first);
        var call = request.ToolCall.ShouldBeOfType<FunctionCallContent>();
        var arguments = new Dictionary<string, object?>(call.Arguments ?? new Dictionary<string, object?>());
        var replayed = new ToolApprovalRequestContent(
            request.RequestId,
            new FunctionCallContent(call.CallId, call.Name, arguments));
        return
        [
            new ChatMessage(ChatRole.User, Question),
            new ChatMessage(ChatRole.Assistant, [replayed]),
            new ChatMessage(ChatRole.User, [replayed.CreateResponse(approved)]),
        ];
    }

    private static JsonElement Arguments(string text) =>
        JsonSerializer.SerializeToElement(new Dictionary<string, object?> { ["text"] = text });

    /// <summary>The HTTP request the agent runs in, as the host's confirmation sees it.</summary>
    private static HttpContext CurrentRequest() => new HttpContextAccessor().HttpContext.ShouldNotBeNull();

    /// <summary>A signed-in caller of a host whose endpoint sends <see cref="RecordWords"/>, requiring sign-in alone.</summary>
    private static AgentCaller Caller() => Caller(Guid.CreateVersion7());

    private static AgentCaller Caller(Guid subject) =>
        AgentCaller.SignedIn("developer", subject, AgentCaller.Sending<RecordWords>());

    private static ToolCallingChatClient Model() =>
        Model(new Dictionary<string, object?> { ["text"] = "one two three" });

    private static ToolCallingChatClient Model(IReadOnlyDictionary<string, object?> arguments) => new(
        ToolName,
        arguments);

    private static ChatClientAgent Agent(
        IChatClient model,
        RecordWordsHandler handler)
    {
        var chatClientAgentOptions = new ChatClientAgentOptions
        {
            Name = "recorder",

            // The host keeps no session and verifies an approval itself (D17, D18): the binding would drop it.
            DisableApprovalResponseBinding = true,
            ChatOptions = new()
            {
                Instructions = "You record the words of a text with the tool.",
                Tools = [Tool(handler)],
            },
        };

        return model.AsAIAgent(chatClientAgentOptions);
    }

    /// <summary>The probe command as the tool the agent is given, sending through a dispatcher to the handler.</summary>
    private static AIFunction Tool(RecordWordsHandler handler) =>
        DispatcherTool.ForConfirmedCommand<RecordWords>(
            Dispatcher(handler),
            "Records the words of a text.");

    private static Dispatcher Dispatcher(RecordWordsHandler handler) =>
        new(new ServiceCollection()
            .AddSingleton<ICommandHandler<RecordWords, Result<int, ApiError>>>(handler)
            .BuildServiceProvider()
            .GetRequiredService);
}
