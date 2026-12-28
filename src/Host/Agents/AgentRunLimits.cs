using System.Globalization;
using System.Numerics;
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
/// file) is refused whatever its size, and one that holds more than <see cref="MaxMessages"/> messages,
/// <see cref="MaxContents"/> contents or <see cref="MaxCharacters"/> characters (its text, a tool call's arguments, an
/// approved call's and a tool's result alike) is refused too, both before the model sees it (#683). The endpoint reads at
/// most <see cref="MaxBodyBytes"/> of a run's body and refuses a larger one as too large: before it reads a byte when the
/// body declares its length, on the read past the limit when it does not.
/// </summary>
public static class AgentRunLimits
{
    public const string Name = "agents.run";

    public const int DefaultPerMinute = 20;

    public const int DefaultPerDay = 300;

    public const int MaxMessages = 100;

    /// <summary>
    /// The most texts, calls, results and approvals in all messages together: an answer with a call holds two, and an
    /// empty one costs the provider something although it has no characters.
    /// </summary>
    public const int MaxContents = 2 * MaxMessages;

    public const int MaxCharacters = 32_000;

    /// <summary>The most UTF-8 takes for one UTF-16 character.</summary>
    private const int BytesPerCharacter = 3;

    /// <summary>What a message carries that is not counted: its id, role and keys, and a tool call's id and type.</summary>
    private const int UncountedBytesPerMessage = 256;

    /// <summary>What a run carries beside its messages: its ids, its state, and an approval's answer.</summary>
    private const int EnvelopeBytes = 8_192;

    /// <summary>
    /// The most bytes of a run's body the endpoint reads: what the largest conversation takes, rounded up to a power of
    /// two. Text that JSON writes as escapes takes more, and may be refused as too large before it has
    /// <see cref="MaxCharacters"/> characters.
    /// </summary>
    public static int MaxBodyBytes { get; } = (int)BitOperations.RoundUpToPowerOf2(
        (uint)((MaxCharacters * BytesPerCharacter) + (MaxMessages * UncountedBytesPerMessage) + EnvelopeBytes));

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
    /// <param name="arrived">
    /// How many messages the browser sent: the conversion merges the calls of consecutive messages into one.
    /// </param>
    /// <param name="messages">The messages the agent would get.</param>
    public static ApiError? Refusal(
        int arrived,
        IReadOnlyList<ChatMessage> messages)
    {
        Ensure.That(messages).IsNotNull();

        var contents = 0;
        var characters = 0L;
        foreach (var content in messages.SelectMany(message => message.Contents))
        {
            var counted = Characters(content);
            if (counted is not { } countedValue) return new AgentRunContentUnsupported();

            contents++;
            characters += countedValue;
        }

        if (Math.Max(arrived, messages.Count) > MaxMessages) return new AgentRunTooLarge();
        if (contents > MaxContents) return new AgentRunTooLarge();
        if (characters > MaxCharacters) return new AgentRunTooLarge();

        return null;
    }

    /// <summary>
    /// The characters of a content the host takes: text, a tool call, its result when that is text or nothing, and
    /// the request for an approval of a call and its answer, each of which counts the call it carries. Any other
    /// content (an image, a link, a hosted file, reasoning, a tool result of media parts or any other object, an
    /// approval of another kind of call, a kind a library adds later) is none: it is not counted, it is refused.
    /// </summary>
    private static long? Characters(AIContent content) => content switch
    {
        TextContent text => text.Text?.Length ?? 0,
        FunctionCallContent call => CallCharacters(call),
        FunctionResultContent { Result: null } => 0,
        FunctionResultContent { Result: string text } => text.Length,
        ToolApprovalRequestContent { ToolCall: FunctionCallContent call } => CallCharacters(call),
        ToolApprovalResponseContent { ToolCall: FunctionCallContent call } => CallCharacters(call),
        _ => null,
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
