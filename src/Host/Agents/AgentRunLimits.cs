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
/// whose conversation holds anything but text, tool calls, their results and approvals of a call (an image, a link, a
/// file) is refused whatever its size, and one that holds more than <see cref="MaxMessages"/> messages or
/// <see cref="MaxCharacters"/> characters (its text, a tool call's arguments, an approved call's and a tool's result
/// alike) is refused too, both before the model sees it (#683). The endpoint reads at most <see cref="MaxBodyBytes"/>
/// of a run's body and refuses a larger one as too large: before it reads a byte when the body declares its length,
/// on the read past the limit when it does not.
/// </summary>
public static class AgentRunLimits
{
    public const string Name = "agents.run";

    public const int DefaultPerMinute = 20;

    public const int DefaultPerDay = 300;

    public const int MaxMessages = 100;

    public const int MaxCharacters = 32_000;

    /// <summary>
    /// The most bytes of a run's body the endpoint reads (#683), derived from the bounds, not chosen beside them:
    /// <see cref="MaxCharacters"/> counted characters of three bytes each, the most UTF-8 takes for one UTF-16 unit as
    /// the browser's <c>JSON.stringify</c> writes it (96 000); 256 bytes for each of <see cref="MaxMessages"/> messages
    /// of what the bound does not count, a message's id, role and keys and a tool call's id, type and escaped
    /// punctuation (25 600); and 8 192 for the run's envelope, its thread and run ids, its state, the approval in its
    /// resume and empty tools, context and forwarded properties. Their sum, 129 792, rounded up to the next power of
    /// two. Two kinds of content can meet it before the character bound: text of raw control characters or lone
    /// surrogates, six bytes each as <c>\u00XX</c>, and a tool call's arguments as the host streams them, whose
    /// non-ASCII and HTML-sensitive characters arrive escaped as <c>\uXXXX</c> and come back with the backslash escaped
    /// again, seven bytes for one counted character. Such a run is refused as too long, which it is.
    /// </summary>
    public const int MaxBodyBytes = 131_072;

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

    /// <summary>
    /// The refusal of a conversation the host does not run, or none when it may be run: content the host does not take,
    /// anywhere in it, is refused as unsupported whatever its size; then a conversation beyond the bounds as too large.
    /// </summary>
    public static Option<ApiError> Refusal(IReadOnlyList<ChatMessage> messages)
    {
        Ensure.That(messages).IsNotNull();

        var characters = 0L;
        foreach (var content in messages.SelectMany(message => message.Contents))
        {
            var counted = Characters(content);
            if (!counted.HasValue) return Option<ApiError>.Some(new AgentRunContentUnsupported());

            characters += counted.Value;
        }

        if (messages.Count > MaxMessages) return Option<ApiError>.Some(new AgentRunTooLarge());
        if (characters > MaxCharacters) return Option<ApiError>.Some(new AgentRunTooLarge());

        return Option<ApiError>.None;
    }

    /// <summary>
    /// The characters of a content the host takes: text, a tool call, its result when that is text or nothing, and
    /// the request for an approval of a call and its answer, each of which counts the call it carries. Any other
    /// content (an image, a link, a hosted file, reasoning, a tool result of media parts or any other object, an
    /// approval of another kind of call, a kind a library adds later) is none: it is not counted, it is refused.
    /// </summary>
    private static Option<long> Characters(AIContent content) => content switch
    {
        TextContent text => Option<long>.Some(text.Text?.Length ?? 0),
        FunctionCallContent call => Option<long>.Some(CallCharacters(call)),
        FunctionResultContent { Result: null } => Option<long>.Some(0),
        FunctionResultContent { Result: string text } => Option<long>.Some(text.Length),
        ToolApprovalRequestContent { ToolCall: FunctionCallContent call } => Option<long>.Some(CallCharacters(call)),
        ToolApprovalResponseContent { ToolCall: FunctionCallContent call } => Option<long>.Some(CallCharacters(call)),
        _ => Option<long>.None,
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
