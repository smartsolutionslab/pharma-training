using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Host.Agents;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>What a run may hold, kind by kind: whatever is not listed is refused, and whatever is listed is counted.</summary>
public class AgentRunLimitsTests
{
    private static readonly JsonSerializerOptions AsTheBrowserWrites = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public void Text_a_call_its_result_and_an_approval_of_a_call_are_taken()
    {
        var call = Call("x");
        AIContent[] contents =
        [
            new TextContent("x"),
            call,
            new FunctionResultContent("call-1", "x"),
            new FunctionResultContent("call-1", null),
            new ToolApprovalRequestContent("approval-1", call),
            new ToolApprovalResponseContent("approval-1", true, call),
        ];

        Refusal(Conversation(contents)).ShouldBeNull();
    }

    [Theory]
    [InlineData("inline data")]
    [InlineData("link")]
    [InlineData("hosted file")]
    [InlineData("reasoning")]
    [InlineData("result that is not text")]
    [InlineData("approval request of another kind of call")]
    [InlineData("approval of another kind of call")]
    [InlineData("kind nobody knows")]
    public void Any_other_content_is_refused_as_unsupported_also_in_a_conversation_that_is_too_long(string kind)
    {
        var text = new TextContent("x");
        var contents = Enumerable.Repeat<AIContent>(text, AgentRunLimits.MaxMessages).Append(Unsupported(kind));

        var refusal = Refusal(Conversation(contents));

        refusal.ShouldBe(new AgentRunContentUnsupported());
    }

    [Theory]
    [InlineData("call")]
    [InlineData("result")]
    [InlineData("approval request")]
    [InlineData("approval")]
    public void A_calls_arguments_and_its_result_count_as_text_does(string kind)
    {
        var text = new string('x', AgentRunLimits.MaxCharacters + 1);
        var call = Call(text);
        AIContent content = kind switch
        {
            "call" => call,
            "result" => new FunctionResultContent("call-1", text),
            "approval request" => new ToolApprovalRequestContent("approval-1", call),
            _ => new ToolApprovalResponseContent("approval-1", true, call),
        };

        var refusal = Refusal(Conversation([content]));

        refusal.ShouldBe(new AgentRunTooLarge());
    }

    [Fact]
    public void The_longest_conversation_in_three_byte_characters_fits_the_body_that_is_read()
    {
        var text = new string('€', AgentRunLimits.MaxCharacters / AgentRunLimits.MaxMessages);
        var messages = Enumerable.Range(0, AgentRunLimits.MaxMessages)
            .Select(_ => new { id = Guid.CreateVersion7(), role = "user", content = text });

        var run = new { threadId = Guid.CreateVersion7(), runId = Guid.CreateVersion7(), messages };

        var body = JsonSerializer.Serialize(run, AsTheBrowserWrites);

        var bytes = Encoding.UTF8.GetByteCount(body);

        bytes.ShouldBeInRange(AgentRunLimits.MaxCharacters * 3, AgentRunLimits.MaxBodyBytes);
    }

    [Theory]
    [InlineData(AgentRunLimits.MaxContents, false)]
    [InlineData(AgentRunLimits.MaxContents + 1, true)]
    public void All_messages_together_have_at_most_the_limits_contents(
        int contents,
        bool refused)
    {
        AIContent[] empty = [.. Enumerable.Range(0, contents).Select(_ => new TextContent(""))];
        var message = new ChatMessage(ChatRole.User, empty);

        var tooLarge = Refusal([message]) is AgentRunTooLarge;

        tooLarge.ShouldBe(refused);
    }

    [Theory]
    [InlineData(AgentRunLimits.MaxMessages, false)]
    [InlineData(AgentRunLimits.MaxMessages + 1, true)]
    public void Messages_count_as_they_arrived_and_as_the_agent_gets_them(
        int messages,
        bool refused)
    {
        var text = new TextContent("x");
        var one = Conversation([text]);
        var all = Conversation(Enumerable.Repeat<AIContent>(text, messages));

        var tooManyArrived = AgentRunLimits.Refusal(messages, one) is AgentRunTooLarge;
        var tooManyForTheAgent = AgentRunLimits.Refusal(1, all) is AgentRunTooLarge;

        tooManyArrived.ShouldBe(refused);
        tooManyForTheAgent.ShouldBe(refused);
    }

    private static ApiError? Refusal(List<ChatMessage> messages) => AgentRunLimits.Refusal(messages.Count, messages);

    /// <summary>A conversation with each content in a message of its own.</summary>
    private static List<ChatMessage> Conversation(IEnumerable<AIContent> contents) =>
        [.. contents.Select(content => new ChatMessage(ChatRole.User, [content]))];

    private static FunctionCallContent Call(string text)
    {
        var arguments = new Dictionary<string, object?> { ["text"] = text };
        return new FunctionCallContent("call-1", "count_words", arguments);
    }

    private static AIContent Unsupported(string kind) => kind switch
    {
        "inline data" => Image(),
        "link" => new UriContent("https://example.org/x.png", "image/png"),
        "hosted file" => new HostedFileContent("file-1"),
        "reasoning" => new TextReasoningContent("x"),
        "result that is not text" => new FunctionResultContent("call-1", Image()),
        "approval request of another kind of call" => new ToolApprovalRequestContent("approval-1", OtherCall.Instance),
        "approval of another kind of call" => new ToolApprovalResponseContent("approval-1", true, OtherCall.Instance),
        _ => new AIContent(),
    };

    private static DataContent Image() => new("data:image/png;base64,eA==");

    private sealed class OtherCall() : ToolCallContent("call-1")
    {
        public static readonly OtherCall Instance = new();
    }
}
