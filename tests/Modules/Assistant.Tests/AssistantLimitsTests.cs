using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.RateLimits;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using Microsoft.Extensions.Configuration;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests;

/// <summary>
/// #616 D13: <c>POST /assistant/answers</c> runs the agent, which may call the model several times, so each user may ask
/// 20 a minute and 300 a day, ADR 0059's numbers for agent runs, unless <c>Assistant:Limits:Answers</c> says otherwise:
/// the host reads them once at startup, and a value that is not a whole number from 1 stops it there, naming the key.
/// Over it, 429 <c>assistant.answer-limit-reached</c>.
/// </summary>
public class AssistantLimitsTests
{
    [Fact]
    public void Without_configuration_a_user_may_ask_for_20_answers_a_minute_and_300_a_day()
    {
        var limit = AssistantLimits.From(new ConfigurationBuilder().Build());

        limit.Name.ShouldBe("assistant.answers");
        AssistantLimits.Answers.ShouldBe("assistant.answers");
        Windows(limit).ShouldBe([(20, TimeSpan.FromMinutes(1)), (300, TimeSpan.FromDays(1))]);
        AssistantLimits.AnswersDefaultPerMinute.ShouldBe(20);
        AssistantLimits.AnswersDefaultPerDay.ShouldBe(300);
    }

    [Fact]
    public void Over_the_limit_the_caller_is_refused_with_answer_limit_reached()
    {
        var limit = AssistantLimits.From(new ConfigurationBuilder().Build());

        limit.Refusal.Code.ShouldBe("assistant.answer-limit-reached");
        limit.Refusal.Status.ShouldBe(System.Net.HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public void A_configured_per_minute_value_replaces_its_default()
    {
        var limit = AssistantLimits.From(Configured(AssistantLimits.AnswersPerMinuteKey, "7"));

        Windows(limit).ShouldBe([(7, TimeSpan.FromMinutes(1)), (300, TimeSpan.FromDays(1))]);
    }

    [Fact]
    public void A_configured_per_day_value_replaces_its_default()
    {
        var limit = AssistantLimits.From(Configured(AssistantLimits.AnswersPerDayKey, "7"));

        Windows(limit).ShouldBe([(20, TimeSpan.FromMinutes(1)), (7, TimeSpan.FromDays(1))]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_value_takes_the_default(string value)
    {
        string[] keys = [AssistantLimits.AnswersPerMinuteKey, AssistantLimits.AnswersPerDayKey];
        foreach (var key in keys)
        {
            var limit = AssistantLimits.From(Configured(key, value));

            Windows(limit).ShouldBe([(20, TimeSpan.FromMinutes(1)), (300, TimeSpan.FromDays(1))], key);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("ten")]
    [InlineData("5.0")]
    [InlineData("+5")]
    public void An_unreadable_value_stops_the_host_naming_the_key(string value)
    {
        string[] keys = [AssistantLimits.AnswersPerMinuteKey, AssistantLimits.AnswersPerDayKey];
        foreach (var key in keys)
        {
            var read = () => AssistantLimits.From(Configured(key, value));

            var refusal = Should.Throw<InvalidOperationException>(read, $"{key} = {value}");
            refusal.Message.ShouldContain(key);
            refusal.Message.ShouldContain("a whole number from 1");
        }
    }

    [Fact]
    public void The_keys_are_the_documented_ones()
    {
        AssistantLimits.AnswersPerMinuteKey.ShouldBe("Assistant:Limits:Answers:PerMinute");
        AssistantLimits.AnswersPerDayKey.ShouldBe("Assistant:Limits:Answers:PerDay");
    }

    private static List<(int Permits, TimeSpan Length)> Windows(UserRateLimit limit) =>
        [.. limit.Windows.Select(window => (window.Permits, window.Length))];

    private static IConfiguration Configured(
        string key,
        string value) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [key] = value })
            .Build();
}
