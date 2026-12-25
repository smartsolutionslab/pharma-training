using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using AGUI.Abstractions;
using AGUI.Server;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A run of an agent calls the model, perhaps several times: every signed-in user has a budget of runs a minute and a
/// day, and a run whose conversation is too long is refused before the model sees it (docs/adr/0059). A run holding
/// anything but text, tool calls, their results and approvals of them is refused whatever its size (#683).
/// </summary>
public class AgentRunLimitsTests
{
    /// <summary>AG-UI's own types, and what Microsoft.Extensions.AI puts into a message, as the host reads.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = JsonTypeInfoResolver.Combine(
            AGUIJsonUtilities.DefaultTypeInfoResolver,
            AIJsonUtilities.DefaultOptions.TypeInfoResolver),
    };

    /// <summary>As the browser's <c>JSON.stringify</c> writes: a character outside ASCII as itself.</summary>
    private static readonly JsonSerializerOptions AsTheBrowserWrites = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public void Without_settings_the_limit_has_the_default_minute_and_day()
    {
        var limit = AgentRunLimits.From(Configuration());

        limit.Name.ShouldBe(AgentRunLimits.Name);
        limit.Refusal.Code.ShouldBe("agents.limit-reached");
        limit.Windows.Select(window => window.Permits).ShouldBe([AgentRunLimits.DefaultPerMinute, AgentRunLimits.DefaultPerDay]);
        limit.Windows.Select(window => window.Length).ShouldBe([TimeSpan.FromMinutes(1), TimeSpan.FromDays(1)]);
    }

    [Fact]
    public void The_settings_change_the_minute_and_the_day()
    {
        var limit = AgentRunLimits.From(Configuration(
            ("Agents:Limits:PerMinute", "3"),
            ("Agents:Limits:PerDay", "40")));

        limit.Windows.Select(window => window.Permits).ShouldBe([3, 40]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("many")]
    public void A_setting_that_is_not_a_whole_number_from_1_stops_the_host_naming_its_key(string value)
    {
        var exception = Should.Throw<InvalidOperationException>(() => AgentRunLimits.From(Configuration(("Agents:Limits:PerMinute", value))));

        exception.Message.ShouldContain("Agents:Limits:PerMinute");
    }

    [Fact]
    public void A_conversation_within_the_bounds_is_accepted()
    {
        IReadOnlyList<ChatMessage> messages =
        [
            new ChatMessage(ChatRole.User, "one two three"),
        ];
        AgentRunLimits.Refusal(messages).HasValue.ShouldBeFalse();
    }

    [Fact]
    public void A_conversation_with_more_messages_than_the_bound_is_refused()
    {
        List<ChatMessage> messages = [.. Enumerable.Range(
            0,
            AgentRunLimits.MaxMessages + 1).Select(_ => new ChatMessage(
            ChatRole.User,
            "x"))];

        var refusal = AgentRunLimits.Refusal(messages);

        refusal.HasValue.ShouldBeTrue();
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Fact]
    public void A_conversation_with_more_characters_than_the_bound_is_refused()
    {
        IReadOnlyList<ChatMessage> messages =
        [
            new ChatMessage(ChatRole.User, new string('x', AgentRunLimits.MaxCharacters + 1)),
        ];
        var refusal = AgentRunLimits.Refusal(messages);

        refusal.HasValue.ShouldBeTrue();
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Fact]
    public void A_tool_calls_arguments_and_results_count_towards_the_characters()
    {
        var half = new string('x', (AgentRunLimits.MaxCharacters / 2) + 1);
        IList<AIContent> contents =
        [
            new FunctionCallContent("call-1", "count_words", new Dictionary<string, object?> { ["text"] = half }),
        ];
        IList<AIContent> aiContents = [new FunctionResultContent("call-1", half)];
        List<ChatMessage> messages =
        [
            new(ChatRole.Assistant, contents),
            new(ChatRole.Tool, aiContents),
        ];

        AgentRunLimits.Refusal(messages).HasValue.ShouldBeTrue();
    }

    [Fact]
    public void An_approved_calls_name_and_arguments_count_towards_the_characters()
    {
        // A resumed run carries the approved call only inside the approval: the history no longer holds it.
        var text = new string('x', AgentRunLimits.MaxCharacters + 1);
        var arguments = new Dictionary<string, object?> { ["text"] = text };
        var call = new FunctionCallContent("call-1", "record_words", arguments);
        IList<AIContent> contents = [new ToolApprovalResponseContent("approval-call-1", true, call)];
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "Record these words."),
            new(ChatRole.User, contents),
        ];

        var refusal = AgentRunLimits.Refusal(messages);

        refusal.HasValue.ShouldBeTrue("an approved call's arguments reach the tool and the model like any other call's");
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Theory]
    [InlineData("small image")]
    [InlineData("image over the character bound")]
    [InlineData("link")]
    [InlineData("hosted file")]
    [InlineData("reasoning")]
    [InlineData("approval of another kind of call")]
    [InlineData("answer to an approval of another kind of call")]
    [InlineData("interrupt request")]
    [InlineData("interrupt response")]
    public void Content_other_than_text_a_call_its_result_or_an_approval_is_refused_whatever_its_size(string kind)
    {
        IList<AIContent> contents = [new TextContent("What does this show?"), Content(kind)];
        IReadOnlyList<ChatMessage> messages =
        [
            new ChatMessage(ChatRole.User, contents),
        ];
        var refusal = AgentRunLimits.Refusal(messages);

        refusal.HasValue.ShouldBeTrue($"{kind} is not what the host takes, whatever it counts");
        refusal.Value.Code.ShouldBe("agents.unsupported-content");
        refusal.Value.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("media parts")]
    [InlineData("an image")]
    [InlineData("JSON")]
    public void A_tool_result_that_is_not_text_is_refused_whatever_it_counts(string kind)
    {
        var refusal = AgentRunLimits.Refusal(Answered(Result(kind)));

        refusal.HasValue.ShouldBeTrue($"a tool result of {kind} is not text, whatever its ToString() counts");
        refusal.Value.Code.ShouldBe("agents.unsupported-content");
        refusal.Value.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("""{ "words": 3 }""")]
    [InlineData(null)]
    public void A_tool_result_of_text_or_nothing_is_taken(string? result)
    {
        AgentRunLimits.Refusal(Answered(result)).HasValue.ShouldBeFalse();
    }

    [Fact]
    public void Content_the_host_does_not_take_is_refused_as_such_in_a_conversation_over_the_bounds()
    {
        var words = Enumerable.Repeat("x", AgentRunLimits.MaxMessages + 1);
        IList<AIContent> contents = [new DataContent(new byte[1], "image/png")];
        List<ChatMessage> messages =
        [
            .. words.Select(word => new ChatMessage(ChatRole.User, word)),
            new(ChatRole.User, contents),
        ];

        var refusal = AgentRunLimits.Refusal(messages);

        refusal.HasValue.ShouldBeTrue();
        refusal.Value.Code.ShouldBe("agents.unsupported-content");
    }

    [Fact]
    public void An_approval_request_and_its_answer_are_taken_and_each_counts_its_call()
    {
        var small = AgentRunLimits.Refusal(Approved(Call("one two three")));
        var refusal = AgentRunLimits.Refusal(Approved(Call(new string('x', (AgentRunLimits.MaxCharacters / 2) + 1))));

        small.HasValue.ShouldBeFalse("a confirmed command's run holds both");
        refusal.HasValue.ShouldBeTrue("the approval's request and its answer each carry the call");
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Fact]
    public void The_largest_conversation_the_bound_admits_fits_the_runs_body_limit()
    {
        // The panel's run at the bound: as many messages as it takes, each as long as the bound allows, in a character
        // UTF-8 writes in three bytes.
        var text = new string('€', AgentRunLimits.MaxCharacters / AgentRunLimits.MaxMessages);
        JsonArray messages = [.. Enumerable.Repeat(text, AgentRunLimits.MaxMessages).Select(Message)];
        var run = new JsonObject
        {
            ["threadId"] = Guid.CreateVersion7().ToString(),
            ["runId"] = Guid.CreateVersion7().ToString(),
            ["state"] = new JsonObject { ["pharmacyId"] = Guid.CreateVersion7().ToString() },
            ["messages"] = messages,
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = new JsonObject(),
        };
        var body = run.ToJsonString(AsTheBrowserWrites);

        var input = JsonSerializer.Deserialize<RunAgentInput>(body, Json).ShouldNotBeNull();
        List<ChatMessage> conversation = [.. input.ToChatRequestContext(Json).Messages];

        AgentRunLimits.Refusal(conversation).HasValue.ShouldBeFalse("the conversation is at the bound, not over it");
        Encoding.UTF8.GetByteCount(body).ShouldBeLessThanOrEqualTo(AgentRunLimits.MaxBodyBytes);
    }

    /// <summary>One part of a message that is not text, a tool call, its result or an approval of a call.</summary>
    private static AIContent Content(string kind) => kind switch
    {
        "small image" => new DataContent(new byte[1], "image/png"),
        "image over the character bound" => new DataContent(new byte[AgentRunLimits.MaxCharacters + 1], "image/png"),
        "link" => new UriContent(new Uri("https://example.org/x-ray.png"), "image/png"),
        "hosted file" => new HostedFileContent("file-1"),
        "reasoning" => new TextReasoningContent("The user wants the x-ray read."),
        "approval of another kind of call" => new ToolApprovalRequestContent("approval-mcp-1", ServerToolCall()),
        "answer to an approval of another kind of call" => new ToolApprovalResponseContent(
            "approval-mcp-1",
            true,
            ServerToolCall()),
        "interrupt request" => new InterruptRequestContent("interrupt-1"),
        "interrupt response" => new InterruptResponseContent("interrupt-1"),
        _ => throw new InvalidOperationException($"The test knows no content of the kind '{kind}'."),
    };

    /// <summary>A call of a tool on an MCP server, which the host does not offer: not a function call.</summary>
    private static McpServerToolCallContent ServerToolCall() => new("mcp-1", "read_file", "files");

    /// <summary>
    /// A tool's result that is not text, as a later AG-UI could make of a tool message's media parts: what its
    /// <c>ToString()</c> gives is not what reaches the model.
    /// </summary>
    private static object Result(string kind) => kind switch
    {
        "media parts" => MediaParts(),
        "an image" => Image(),
        "JSON" => JsonElement.Parse("""{ "words": 3 }"""),
        _ => throw new InvalidOperationException($"The test knows no tool result of the kind '{kind}'."),
    };

    private static List<AIContent> MediaParts() => [Image()];

    /// <summary>An image whose bytes alone are over the character bound.</summary>
    private static DataContent Image() => new(new byte[AgentRunLimits.MaxCharacters + 1], "image/png");

    /// <summary>The model's call and the tool's answer to it, as a run's history holds them.</summary>
    private static List<ChatMessage> Answered(object? result)
    {
        IList<AIContent> contents = [new FunctionResultContent("call-1", result)];

        return [
            new(ChatRole.User, "Record these words."),
            new(ChatRole.Assistant, [Call("one two three")]),
            new(ChatRole.Tool, contents),
        ];
    }

    private static FunctionCallContent Call(string text) => new(
        "call-1",
        "record_words",
        new Dictionary<string, object?> { ["text"] = text });

    /// <summary>A resumed run of a confirmed command: the approval the model asked for and the user's answer.</summary>
    private static List<ChatMessage> Approved(FunctionCallContent call)
    {
        IList<AIContent> contents = [new ToolApprovalRequestContent("approval-call-1", call)];

        IList<AIContent> aiContents = [new ToolApprovalResponseContent("approval-call-1", true, call)];
        return [
            new(ChatRole.User, "Record these words."),
            new(ChatRole.Assistant, contents),
            new(ChatRole.User, aiContents),
        ];
    }

    /// <summary>A user message as the panel sends it: an id of its own, its role and its text.</summary>
    private static JsonObject Message(string text) => new()
    {
        ["id"] = Guid.CreateVersion7().ToString(),
        ["role"] = "user",
        ["content"] = text,
    };

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => new KeyValuePair<string, string?>(
                setting.Key,
                setting.Value)))
            .Build();
}
