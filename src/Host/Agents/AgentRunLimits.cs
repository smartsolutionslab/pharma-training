using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.RateLimits;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// What one signed-in user may spend on a host's agents (docs/adr/0059). Every run may call the model several times, so
/// each user has <see cref="DefaultPerMinute"/> runs a minute and <see cref="DefaultPerDay"/> a day unless the host's
/// configuration says otherwise under <c>Agents:Limits</c>, like the editorial model limits (docs/adr/0020); a blank or
/// absent value takes the default, and a value that is not a whole number from 1 stops the host, naming the key. A run
/// whose conversation holds more than <see cref="MaxMessages"/> messages or <see cref="MaxCharacters"/> characters (its
/// text, a tool call's arguments, an approved call's and a tool's result alike) is refused before the model sees it.
/// </summary>
public static class AgentRunLimits
{
    public const string Name = "agents.run";

    public const int DefaultPerMinute = 20;

    public const int DefaultPerDay = 300;

    public const int MaxMessages = 100;

    public const int MaxCharacters = 32_000;

    public const string PerMinuteKey = "Agents:Limits:PerMinute";

    public const string PerDayKey = "Agents:Limits:PerDay";

    public static UserRateLimit From(IConfiguration configuration)
    {
        Ensure.That(configuration).IsNotNull();

        return UserRateLimit.Of(
            Name,
            new AgentRunLimitReached(),
            UserRateWindow.Of(PermitsAt(configuration, PerMinuteKey, DefaultPerMinute), TimeSpan.FromMinutes(1)),
            UserRateWindow.Of(PermitsAt(configuration, PerDayKey, DefaultPerDay), TimeSpan.FromDays(1)));
    }

    /// <summary>The refusal of a conversation beyond the bounds, or none when it is within them.</summary>
    public static Option<ApiError> TooLarge(IReadOnlyList<ChatMessage> messages)
    {
        Ensure.That(messages).IsNotNull();

        if (messages.Count > MaxMessages) return Option<ApiError>.Some(new AgentRunTooLarge());

        var characters = 0L;
        foreach (var content in messages.SelectMany(message => message.Contents))
        {
            characters += Characters(content);
            if (characters > MaxCharacters) return Option<ApiError>.Some(new AgentRunTooLarge());
        }

        return Option<ApiError>.None;
    }

    private static long Characters(AIContent content) => content switch
    {
        TextContent text => text.Text?.Length ?? 0,
        FunctionCallContent call => CallCharacters(call),
        ToolApprovalResponseContent { ToolCall: FunctionCallContent call } => CallCharacters(call),
        FunctionResultContent result => result.Result?.ToString()?.Length ?? 0,
        _ => 0,
    };

    private static long CallCharacters(FunctionCallContent call) =>
        call.Name.Length + (call.Arguments?.Sum(argument => argument.Key.Length + (argument.Value?.ToString()?.Length ?? 0)) ?? 0);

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
