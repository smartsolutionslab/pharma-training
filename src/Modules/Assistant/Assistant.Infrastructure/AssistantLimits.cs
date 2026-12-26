using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.RateLimits;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using Microsoft.Extensions.Configuration;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure;

/// <summary>
/// The per-user limit on <c>POST /assistant/answers</c> (#616 D13, docs/adr/0020): one question runs the agent, which
/// may call the model several times, so each user may ask <see cref="AnswersDefaultPerMinute"/> a minute and
/// <see cref="AnswersDefaultPerDay"/> a day, ADR 0059's numbers for agent runs, unless the host's configuration says
/// otherwise under <c>Assistant:Limits:Answers</c> (ADR 0007). A blank or absent value takes the default; a value that
/// is not a whole number from 1 stops the host at startup, naming the key. Over it, 429
/// <c>assistant.answer-limit-reached</c>.
/// </summary>
public static class AssistantLimits
{
    public const string Answers = "assistant.answers";

    public const int AnswersDefaultPerMinute = 20;

    public const int AnswersDefaultPerDay = 300;

    public const string AnswersPerMinuteKey = "Assistant:Limits:Answers:PerMinute";

    public const string AnswersPerDayKey = "Assistant:Limits:Answers:PerDay";

    /// <summary>The answers' limit, read once from the host's configuration.</summary>
    public static UserRateLimit From(IConfiguration configuration)
    {
        Ensure.That(configuration).IsNotNull();

        return UserRateLimit.Of(
            Answers,
            AssistantFailures.AnswerLimitReached(),
            UserRateWindow.Of(
                PermitsAt(configuration, AnswersPerMinuteKey, AnswersDefaultPerMinute),
                TimeSpan.FromMinutes(1)),
            UserRateWindow.Of(PermitsAt(configuration, AnswersPerDayKey, AnswersDefaultPerDay), TimeSpan.FromDays(1)));
    }

    private static int PermitsAt(
        IConfiguration configuration,
        string key,
        int fallback)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value)) return fallback;

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var permits) || permits < 1)
        {
            throw new InvalidOperationException($"The setting {key} is '{value}'; it accepts a whole number from 1, or nothing for {fallback}.");
        }

        return permits;
    }
}
