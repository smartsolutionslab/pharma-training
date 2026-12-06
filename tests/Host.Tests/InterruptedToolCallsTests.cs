using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A tool call an earlier run left unanswered gets a tool message saying it was interrupted, right after the calls, so
/// the provider accepts the history and the model knows it tried; a history whose calls are all answered stays as it was.
/// </summary>
public class InterruptedToolCallsTests
{
    [Fact]
    public void A_history_whose_calls_are_all_answered_stays_as_it_was()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "one two three"),
            Calls("call-1"),
            Results("call-1"),
            new(ChatRole.Assistant, "Three words."),
            new(ChatRole.User, "four five"),
        ];

        messages.WithInterruptedCallsAnswered().ShouldBe(messages);
    }

    [Fact]
    public void An_unanswered_call_gets_a_result_saying_it_was_interrupted_before_the_next_message()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "one two three"),
            Calls("call-1"),
            new(ChatRole.User, "four five"),
        ];

        var repaired = messages.WithInterruptedCallsAnswered();

        repaired.Count.ShouldBe(4);
        repaired[..2].ShouldBe(messages[..2]);
        Interrupted(repaired[2]).ShouldBe(["call-1"]);
        repaired[3].ShouldBe(messages[2]);
    }

    [Fact]
    public void Of_two_calls_only_the_unanswered_one_gets_the_interrupted_result_after_the_others_result()
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "count"),
            Calls("call-1", "call-2"),
            Results("call-1"),
            new(ChatRole.User, "again"),
        ];

        var repaired = messages.WithInterruptedCallsAnswered();

        repaired.Count.ShouldBe(5);
        repaired[..3].ShouldBe(messages[..3]);
        Interrupted(repaired[3]).ShouldBe(["call-2"]);
        repaired[4].ShouldBe(messages[3]);
    }

    [Fact]
    public void A_call_at_the_end_of_the_history_gets_the_interrupted_result_last()
    {
        List<ChatMessage> messages = [new(ChatRole.User, "one two three"), Calls("call-1")];

        var repaired = messages.WithInterruptedCallsAnswered();

        repaired.Count.ShouldBe(3);
        Interrupted(repaired[2]).ShouldBe(["call-1"]);
    }

    [Fact]
    public void A_history_without_tool_calls_stays_as_it_was()
    {
        List<ChatMessage> messages = [new(ChatRole.User, "hello"), new(ChatRole.Assistant, "Hello.")];

        messages.WithInterruptedCallsAnswered().ShouldBe(messages);
    }

    private static ChatMessage Calls(params string[] callIds) =>
        new(
            ChatRole.Assistant,
            [.. callIds.Select(callId => (AIContent)new FunctionCallContent(callId, "count_words"))]);

    private static ChatMessage Results(params string[] callIds) =>
        new(
            ChatRole.Tool,
            [.. callIds.Select(callId => (AIContent)new FunctionResultContent(callId, "3"))]);

    /// <summary>The calls a tool message reports as interrupted; it fails the test when the message is anything else.</summary>
    private static List<string> Interrupted(ChatMessage message)
    {
        message.Role.ShouldBe(ChatRole.Tool);
        List<FunctionResultContent> results = [.. message.Contents.Select(content => content.ShouldBeOfType<FunctionResultContent>())];
        results.ShouldAllBe(result => Equals(result.Result, InterruptedToolCalls.Result));
        return [.. results.Select(result => result.CallId)];
    }
}
