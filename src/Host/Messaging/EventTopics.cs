using System.Text.RegularExpressions;
using SmartSolutionsLab.PharmaTraining.Contracts;
using Wolverine;

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// Which event an envelope from Azure Service Bus may carry (docs/adr/0053, replacing ADR 0011's D5): exactly the event of
/// the topic it arrived through. Service Bus vouches for no sender, and Wolverine dispatches by the message type the sender
/// sets, whatever topic it sent to. Each topic carries one event, and each service may send to its own module's events'
/// topics alone (the AppHost's role assignments), so an envelope whose type is its topic's event was put there by the module
/// that declares it.
/// </summary>
public static partial class EventTopics
{
    private const string Local = "local";

    private const string ServiceBus = "asb";

    private const string TopicHost = "topic";

    private static readonly string ContractsNamespace = typeof(IntegrationEvent).Namespace
        ?? throw new InvalidOperationException("IntegrationEvent is declared in a namespace.");

    /// <summary>The topic of an event: the event's full name in lower case, as the AppHost declares it.</summary>
    public static string Of(Type @event)
    {
        Ensure.That(@event).IsNotNull();

        return (@event.FullName ?? @event.Name).ToLowerInvariant();
    }

    /// <summary>
    /// Why the envelope must not be handled, or nothing when it may: an envelope from this host's local queues
    /// (<c>local://</c>) was published by this host and is not checked; any other only when it is an integration event of a
    /// module that arrived through that event's own topic. Wolverine's own control messages come through the database and
    /// reach no consumer.
    /// </summary>
    public static string? RefusalOf(Envelope envelope)
    {
        Ensure.That(envelope).IsNotNull();

        // Only this host's local queues are exempt. Anything else, an envelope without a destination included, is checked,
        // so a change in where Wolverine says an envelope came from fails closed.
        if (envelope.Destination is { Scheme: Local }) return null;

        var message = envelope.Message?.GetType();
        var type = message?.FullName ?? envelope.MessageType ?? "(no type)";
        if (message is null || ModuleOf(message.FullName) is null)
        {
            return $"Message {envelope.Id} of type {type} from {envelope.Destination} is no integration event of a module; nothing else travels on Service Bus.";
        }

        var topic = TopicOf(envelope.Destination);
        if (topic is null)
        {
            return $"Message {envelope.Id} of type {type} came from {envelope.Destination?.ToString() ?? "nowhere"}, which is no topic subscription; an event from Service Bus arrives through its own topic alone.";
        }

        return string.Equals(topic, Of(message), StringComparison.Ordinal)
            ? null
            : $"Message {envelope.Id} of type {type} arrived through the topic '{topic}', which carries {Of(message)}'s events alone; only its own topic may bring it.";
    }

    /// <summary>
    /// The module of a type named <c>SmartSolutionsLab.PharmaTraining.Contracts.&lt;Module&gt;.&lt;Event&gt;</c>, or nothing for any
    /// other name. Both segments are ASCII letters, digits and underscores only: a control character, a space, punctuation or
    /// a non-ASCII letter names no module (#230).
    /// </summary>
    public static string? ModuleOf(string? typeName)
    {
        if (typeName is null || !typeName.StartsWith(ContractsNamespace + ".", StringComparison.Ordinal)) return null;

        var match = ModuleAndEvent().Match(typeName, ContractsNamespace.Length + 1);
        return match.Success ? match.Groups["module"].Value : null;
    }

    /// <summary>The topic of a subscription listener's address, <c>asb://topic/&lt;topic&gt;/&lt;subscription&gt;</c>, or nothing.</summary>
    private static string? TopicOf(Uri? destination)
    {
        if (destination is not { Scheme: ServiceBus } || !string.Equals(
            destination.Host,
            TopicHost,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var segments = destination.AbsolutePath.Trim('/').Split('/');
        return segments.Length == 2 && segments.All(segment => segment.Length > 0) ? Uri.UnescapeDataString(segments[0]).ToLowerInvariant() : null;
    }

    // \z, not $: $ also matches before a final newline. The match starts after the namespace, so \G anchors it there.
    [GeneratedRegex(@"\G(?<module>[A-Za-z0-9_]+)\.[A-Za-z0-9_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex ModuleAndEvent();
}
