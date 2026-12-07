using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using SmartSolutionsLab.PharmaTraining.Host.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A run of an agent calls the model, perhaps several times: every signed-in user has a budget of runs a minute and a
/// day, and a run whose conversation is too long is refused before the model sees it (docs/adr/0059).
/// </summary>
public class AgentRunLimitsTests
{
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
        AgentRunLimits.TooLarge([new ChatMessage(ChatRole.User, "one two three")]).HasValue.ShouldBeFalse();
    }

    [Fact]
    public void A_conversation_with_more_messages_than_the_bound_is_refused()
    {
        List<ChatMessage> messages = [.. Enumerable.Range(
            0,
            AgentRunLimits.MaxMessages + 1).Select(_ => new ChatMessage(
            ChatRole.User,
            "x"))];

        var refusal = AgentRunLimits.TooLarge(messages);

        refusal.HasValue.ShouldBeTrue();
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Fact]
    public void A_conversation_with_more_characters_than_the_bound_is_refused()
    {
        var refusal = AgentRunLimits.TooLarge([new ChatMessage(
            ChatRole.User,
            new string('x', AgentRunLimits.MaxCharacters + 1))]);

        refusal.HasValue.ShouldBeTrue();
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    [Fact]
    public void A_tool_calls_arguments_and_results_count_towards_the_characters()
    {
        var half = new string('x', (AgentRunLimits.MaxCharacters / 2) + 1);
        List<ChatMessage> messages =
        [
            new(
                ChatRole.Assistant,
                [new FunctionCallContent(
                    "call-1",
                    "count_words",
                    new Dictionary<string, object?> { ["text"] = half })]),
            new(ChatRole.Tool, [new FunctionResultContent("call-1", half)]),
        ];

        AgentRunLimits.TooLarge(messages).HasValue.ShouldBeTrue();
    }

    [Fact]
    public void An_approved_calls_name_and_arguments_count_towards_the_characters()
    {
        // A resumed run carries the approved call only inside the approval: the history no longer holds it.
        var call = new FunctionCallContent(
            "call-1",
            "record_words",
            new Dictionary<string, object?> { ["text"] = new string('x', AgentRunLimits.MaxCharacters + 1) });
        List<ChatMessage> messages =
        [
            new(ChatRole.User, "Record these words."),
            new(ChatRole.User, [new ToolApprovalResponseContent("approval-call-1", true, call)]),
        ];

        var refusal = AgentRunLimits.TooLarge(messages);

        refusal.HasValue.ShouldBeTrue("an approved call's arguments reach the tool and the model like any other call's");
        refusal.Value.Code.ShouldBe("agents.run-too-large");
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => new KeyValuePair<string, string?>(
                setting.Key,
                setting.Value)))
            .Build();
}
