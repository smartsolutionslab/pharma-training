using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// The agent panel's endpoint as a service host maps it, <c>POST /&lt;module&gt;/agents/{name}</c>, with everything
/// <c>MapAgentUi()</c> puts on it (#683): routing limits the body a run reads, a body the server refuses as too large
/// while the run reads it is answered as a run too large, and a run holding anything but text, tool calls, their results
/// and approvals is refused before it is dispatched, whatever its size. The request delegate is invoked directly, with
/// authorization already passed, as <c>UserRateLimitEndpointTests</c> invokes its own.
/// </summary>
public sealed class AgentUiEndpointsTests : IAsyncDisposable
{
    private const string Route = "/sample/agents/{name}";

    /// <summary>The one message of <c>agents.invalid-input</c> (ADR 0027), whatever the library refused.</summary>
    private const string InvalidInput = "The request is not a conversation the assistant can take.";

    /// <summary>The one message of <c>agents.not-found</c>, whichever name was asked for.</summary>
    private const string NotFound = "There is no agent of that name.";

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));
    private readonly IDispatcher dispatcher = Substitute.For<IDispatcher>();
    private readonly WebApplication app;

    public AgentUiEndpointsTests()
    {
        dispatcher
            .QueryAsync(
                Arg.Any<IQuery<Result<IAsyncEnumerable<ChatResponseUpdate>, ApiError>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Result<IAsyncEnumerable<ChatResponseUpdate>, ApiError>.Success(AsyncEnumerable.Empty<ChatResponseUpdate>()));
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddSingleton(dispatcher);
        var agentConversation = new AgentConversation(
            "assistant",
            typeof(IAgentConversation),
            Conversation);
        builder.Services.AddSingleton(agentConversation);
        builder.Services.AddAgentUi(builder.Configuration, builder.Environment);
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.MapAgentUi();
    }

    [Theory]
    [InlineData("data")]
    [InlineData("url")]
    [InlineData("file")]
    public async Task A_run_whose_message_holds_an_image_a_link_or_a_file_is_refused_before_it_is_dispatched(string source)
    {
        var answer = await PostAsync(new MemoryStream(Encoding.UTF8.GetBytes(Run(Part(source)))));

        answer.Status.ShouldBe(StatusCodes.Status400BadRequest, answer.Body);
        answer.Body.ShouldContain("agents.unsupported-content");
        dispatcher.ReceivedCalls().ShouldBeEmpty("nothing the run holds is dispatched");
    }

    /// <summary>
    /// A run AG-UI's types read but cannot turn into a conversation (#750): a message of a role it knows no chat role
    /// for, media it cannot decode, of no media type or whose source it does not know, a link that is not one, a tool
    /// call whose arguments are not JSON, or a null for the messages, a message, a tool call or its function. Each is
    /// the caller's mistake, refused with the code for a body that is not a run and its one message, never with the
    /// library's exception text, and nothing is dispatched.
    /// </summary>
    [Theory]
    [InlineData("reasoning")]
    [InlineData("activity")]
    [InlineData("invalid-base64")]
    [InlineData("data-without-media-type")]
    [InlineData("unknown-source")]
    [InlineData("unparsable-url")]
    [InlineData("arguments-not-json")]
    [InlineData("messages-null")]
    [InlineData("message-null")]
    [InlineData("tool-call-null")]
    [InlineData("function-null")]
    public async Task A_run_that_is_not_a_conversation_is_refused_as_invalid_input_without_the_librarys_text(string message)
    {
        var answer = await PostAsync(new MemoryStream(Encoding.UTF8.GetBytes(RunOf(Malformed(message)))));

        answer.Status.ShouldBe(StatusCodes.Status400BadRequest, answer.Body);
        var problem = JsonElement.Parse(answer.Body);
        problem.GetProperty("code").GetString().ShouldBe("agents.invalid-input");
        problem.GetProperty("title").GetString().ShouldBe(InvalidInput);
        dispatcher.ReceivedCalls().ShouldBeEmpty("nothing the run holds is dispatched");
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_refused_as_invalid_input_without_the_parsers_text()
    {
        var answer = await PostAsync(new MemoryStream(Encoding.UTF8.GetBytes("{ \"messages\": [")));

        answer.Status.ShouldBe(StatusCodes.Status400BadRequest, answer.Body);
        var problem = JsonElement.Parse(answer.Body);
        problem.GetProperty("code").GetString().ShouldBe("agents.invalid-input");
        problem.GetProperty("title").GetString().ShouldBe(InvalidInput);
    }

    [Fact]
    public async Task A_run_of_an_agent_no_module_registers_is_not_found_with_one_message()
    {
        var answer = await PostAsync(new MemoryStream(Encoding.UTF8.GetBytes(Run(Part("url")))), "nobody");

        answer.Status.ShouldBe(StatusCodes.Status404NotFound, answer.Body);
        var problem = JsonElement.Parse(answer.Body);
        problem.GetProperty("code").GetString().ShouldBe("agents.not-found");
        problem.GetProperty("title").GetString().ShouldBe(NotFound);
    }

    [Fact]
    public async Task A_body_the_server_refuses_as_too_large_while_the_run_reads_it_is_answered_as_a_run_too_large()
    {
        var answer = await PostAsync(new RefusedBody(StatusCodes.Status413PayloadTooLarge));

        answer.Status.ShouldBe(StatusCodes.Status413PayloadTooLarge, answer.Body);
        answer.Body.ShouldContain("agents.run-too-large");
        dispatcher.ReceivedCalls().ShouldBeEmpty("nothing is dispatched");
    }

    [Fact]
    public async Task Another_refusal_of_the_body_by_the_server_is_left_to_the_hosts_error_handling()
    {
        var refusal = await Should.ThrowAsync<BadHttpRequestException>(() => PostAsync(new RefusedBody(StatusCodes.Status400BadRequest)));

        refusal.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        dispatcher.ReceivedCalls().ShouldBeEmpty("nothing is dispatched");
    }

    [Fact]
    public void The_agent_run_endpoint_reads_at_most_the_runs_body_limit()
    {
        var limit = Endpoint().Metadata.GetMetadata<IRequestSizeLimitMetadata>().ShouldNotBeNull();

        limit.MaxRequestBodySize.ShouldBe(AgentRunLimits.MaxBodyBytes);
    }

    public async ValueTask DisposeAsync() => await app.DisposeAsync();

    /// <summary>The assistant's query, as a module's would be started from the run's messages and state.</summary>
    private static IAgentConversation Conversation(
        IReadOnlyList<ChatMessage> messages,
        JsonElement? state)
    {
        var query = Substitute.For<IAgentConversation>();
        query.Messages.Returns(messages);
        query.State.Returns(state);
        return query;
    }

    /// <summary>A run of the panel whose one user message holds a text part and the part given.</summary>
    private static string Run(string part) =>
        $$"""
        {
          "threadId": "thread-1",
          "runId": "run-1",
          "state": {},
          "messages": [{ "id": "message-1", "role": "user", "content": [{ "type": "text", "text": "What does this show?" }, {{part}}] }],
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    /// <summary>
    /// An AG-UI media part from the source given: an image carried inline, larger than the conversation's character bound;
    /// an image behind a link the provider would fetch; or a document already in the provider's files.
    /// </summary>
    private static string Part(string source) => source switch
    {
        "data" => $$"""{ "type": "image", "source": { "type": "data", "value": "{{Convert.ToBase64String(new byte[AgentRunLimits.MaxCharacters + 1])}}", "mimeType": "image/png" } }""",
        "url" => """{ "type": "image", "source": { "type": "url", "value": "https://example.org/x-ray.png" } }""",
        "file" => """{ "type": "document", "source": { "type": "file", "value": "file-1", "provider": "openai", "mimeType": "application/pdf" } }""",
        _ => throw new InvalidOperationException($"The test knows no AG-UI source '{source}'."),
    };

    /// <summary>A run of the panel whose messages are the ones given, as JSON.</summary>
    private static string RunOf(string messages) =>
        $$"""
        {
          "threadId": "thread-1",
          "runId": "run-1",
          "state": {},
          "messages": {{messages}},
          "tools": [],
          "context": [],
          "forwardedProps": {}
        }
        """;

    /// <summary>The messages of a run AG-UI reads but cannot turn into a conversation, of the kind named.</summary>
    private static string Malformed(string kind) => kind switch
    {
        "reasoning" => """[{ "id": "message-1", "role": "reasoning", "content": "Thinking it over." }]""",
        "activity" => """[{ "id": "message-1", "role": "activity", "activityType": "progress", "content": { "step": 1 } }]""",
        "invalid-base64" => UserSaying("""{ "type": "image", "source": { "type": "data", "value": "not base64!", "mimeType": "image/png" } }"""),
        "data-without-media-type" => UserSaying("""{ "type": "image", "source": { "type": "data", "value": "AAAA" } }"""),
        "unknown-source" => UserSaying("""{ "type": "image", "source": { "type": "pigeon", "value": "x-ray.png" } }"""),
        "unparsable-url" => UserSaying("""{ "type": "image", "source": { "type": "url", "value": "http://exa mple:port/x-ray.png" } }"""),
        "arguments-not-json" =>
            """
            [
              { "id": "message-1", "role": "user", "content": "Find my courses." },
              { "id": "message-2", "role": "assistant", "toolCalls": [{ "id": "call-1", "type": "function", "function": { "name": "find", "arguments": "{ not json" } }] },
              { "id": "message-3", "role": "tool", "toolCallId": "call-1", "content": "[]" }
            ]
            """,
        "messages-null" => "null",
        "message-null" => "[null]",
        "tool-call-null" => AssistantCalling("null"),
        "function-null" => AssistantCalling("""{ "id": "call-1", "type": "function", "function": null }"""),
        _ => throw new InvalidOperationException($"The test knows no malformed run '{kind}'."),
    };

    /// <summary>A user's message, then an assistant's whose one tool call is the one given, as JSON.</summary>
    private static string AssistantCalling(string toolCall) =>
        $$"""
        [
          { "id": "message-1", "role": "user", "content": "Find my courses." },
          { "id": "message-2", "role": "assistant", "toolCalls": [{{toolCall}}] }
        ]
        """;

    private static string UserSaying(string part) =>
        $$"""[{ "id": "message-1", "role": "user", "content": [{ "type": "text", "text": "What does this show?" }, {{part}}] }]""";

    private RouteEndpoint Endpoint() =>
        ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == Route);

    /// <summary>The run, posted to the assistant by a signed-in caller of their own: the status and the body answered.</summary>
    private async Task<Answer> PostAsync(
        Stream body,
        string agent = "assistant")
    {
        await using var scope = app.Services.CreateAsyncScope();
        await using (body)
        {
            using var response = new MemoryStream();
            IEnumerable<Claim> claims = [new Claim("sub", Guid.CreateVersion7().ToString())];
            var context = new DefaultHttpContext
            {
                RequestServices = scope.ServiceProvider,
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Bearer")),
            };
            context.Request.Method = HttpMethods.Post;
            context.Request.Path = $"/sample/agents/{agent}";
            context.Request.RouteValues["name"] = agent;
            context.Request.ContentType = "application/json";
            context.Request.Body = body;
            context.Response.Body = response;

            await Endpoint().RequestDelegate!(context);

            return new Answer(context.Response.StatusCode, Encoding.UTF8.GetString(response.ToArray()));
        }
    }

    private sealed record Answer(
        int Status,
        string Body);
}
