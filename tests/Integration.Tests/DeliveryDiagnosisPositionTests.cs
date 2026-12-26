namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #590 (review of #594): where the diagnosis says an envelope sits in the module's subscriptions. A peek that stopped at
/// its limit has not seen every message, so an envelope not found in it may still be there: the position is then unknown,
/// not "none of them". Read from counts alone; no app is started.
/// </summary>
[Trait("Scope", "Platform")]
public class DeliveryDiagnosisPositionTests
{
    private static readonly PeekedQueue Empty = new(0, false, false);

    [Fact]
    public void An_envelope_found_in_no_queue_that_was_peeked_to_its_end_is_in_none_of_them()
    {
        var counts = new[] { new SubscriptionCount("a", new PeekedQueue(3, false, false), Empty) };

        DeliveryDiagnosis.Position(counts).ShouldBe("the envelope is in none of them.");
    }

    [Fact]
    public void An_envelope_not_found_in_a_queue_whose_peek_stopped_at_its_limit_has_an_unknown_position()
    {
        var counts = new[]
        {
            new SubscriptionCount("a", Empty, Empty),
            new SubscriptionCount("b", new PeekedQueue(5000, true, false), Empty),
        };

        DeliveryDiagnosis.Position(counts).ShouldBe("the envelope is not among the messages peeked, but active in b was peeked only to its limit, so where it is is unknown.");
    }

    [Fact]
    public void An_envelope_found_is_placed_even_where_another_peek_stopped_at_its_limit()
    {
        var counts = new[]
        {
            new SubscriptionCount("a", new PeekedQueue(1, false, true), Empty),
            new SubscriptionCount("b", Empty, new PeekedQueue(5000, true, false)),
        };

        DeliveryDiagnosis.Position(counts).ShouldBe("the envelope is active in a.");
    }
}
