using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Host.Messaging;
using Wolverine;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// Where an event may come from (docs/adr/0053, replacing ADR 0011's D5): through its own topic alone, or from this host's
/// own local queues. An envelope without a destination, from the database's control queue, from a queue or through another
/// event's topic is refused, so a change in where Wolverine says an envelope came from fails closed; and an event through its
/// own topic is accepted, so failing closed is not failing always.
/// </summary>
public class EventTopicsTests
{
    private static readonly string MembershipStartedTopic = typeof(MembershipStartedV1).FullName!.ToLowerInvariant();

    [Fact]
    public void An_events_topic_is_its_full_name_in_lower_case()
    {
        EventTopics.Of(typeof(MembershipStartedV1)).ShouldBe("smartsolutionslab.pharmatraining.contracts.organisation.membershipstartedv1");
    }

    [Fact]
    public void An_event_through_its_own_topic_is_accepted()
    {
        var envelope = EnvelopeOf(MembershipStarted(), $"asb://topic/{MembershipStartedTopic}/compliance");

        EventTopics.RefusalOf(envelope).ShouldBeNull();
    }

    [Fact]
    public void An_event_through_its_own_topic_named_in_another_case_is_accepted()
    {
        var envelope = EnvelopeOf(
            MembershipStarted(),
            $"asb://topic/{typeof(MembershipStartedV1).FullName}/compliance");

        EventTopics.RefusalOf(envelope).ShouldBeNull();
    }

    [Fact]
    public void An_event_through_another_events_topic_is_refused()
    {
        var courseVersionTopic = typeof(CourseVersionPublishedV2).FullName!.ToLowerInvariant();
        var envelope = EnvelopeOf(MembershipStarted(), $"asb://topic/{courseVersionTopic}/compliance");

        var refusal = EventTopics.RefusalOf(envelope);

        refusal.ShouldNotBeNull("An event that came through another event's topic is accepted.");
        refusal.ShouldContain(courseVersionTopic);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("dbcontrol://node/")]
    [InlineData("asb://queue/compliance")]
    [InlineData("rabbitmq://queue/compliance")]
    [InlineData("asb://topic/smartsolutionslab.pharmatraining.contracts.organisation.membershipstartedv1")]
    public void An_event_from_anywhere_but_a_topic_subscription_or_a_local_queue_is_refused(string? destination)
    {
        var envelope = EnvelopeOf(MembershipStarted(), destination);

        EventTopics.RefusalOf(envelope).ShouldNotBeNull($"An event from {destination ?? "no destination"} is accepted.");
    }

    [Fact]
    public void An_envelope_from_a_local_queue_is_not_checked()
    {
        var envelope = EnvelopeOf("no integration event of a module", "local://durable/");

        EventTopics.RefusalOf(envelope).ShouldBeNull();
    }

    [Fact]
    public void A_message_that_is_no_modules_event_is_refused_even_through_a_topic()
    {
        var envelope = EnvelopeOf(
            "no integration event of a module",
            $"asb://topic/{MembershipStartedTopic}/compliance");

        EventTopics.RefusalOf(envelope).ShouldNotBeNull();
    }

    private static Envelope EnvelopeOf(
        object message,
        string? destination) =>
        new(message) { Destination = destination is null ? null : new Uri(destination) };

    private static MembershipStartedV1 MembershipStarted() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Ada Lovelace",
            JobFunctionV1.Pta,
            MembershipRoleV1.Employee,
            new FakeTimeProvider().GetUtcNow());
}
