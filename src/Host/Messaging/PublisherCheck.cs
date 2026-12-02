using Wolverine;

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// Middleware before every consumer: an event from Service Bus that did not arrive through its own topic
/// (<see cref="EventTopics"/>) fails with <see cref="ForgedPublisherException"/>, which is dead-lettered at once, so no
/// consumer handles it (docs/adr/0053).
/// </summary>
public static class PublisherCheck
{
    public static void Before(Envelope envelope)
    {
        Ensure.That(envelope).IsNotNull();

        if (EventTopics.RefusalOf(envelope) is { } refusal)
        {
            throw new ForgedPublisherException(refusal);
        }
    }
}
