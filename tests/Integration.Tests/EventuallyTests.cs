namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #608: what one service learns from another's event arrives a moment later, so a test that reads such a state once can
/// read it before the event has been handled (the demo seed test counted 6 catalog titles of 7). <see cref="Eventually"/>
/// reads again until the state is the one expected, within a bound, and answers the last state it read, so the test's
/// own assertion names what was there. Read from values alone; no app is started.
/// </summary>
[Trait("Scope", "Platform")]
public class EventuallyTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    [Fact]
    public async Task A_state_that_arrives_after_the_first_read_is_read_again_until_it_is_there()
    {
        var titles = new Queue<int>([6, 6, 7]);

        var read = await Eventually.UntilAsync(
            _ => Task.FromResult(titles.Dequeue()),
            count => count == 7,
            Bound,
            Interval,
            TestContext.Current.CancellationToken);

        read.ShouldBe(7);
        titles.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_state_that_is_there_at_once_is_read_once()
    {
        var reads = 0;

        var read = await Eventually.UntilAsync(
            _ => Task.FromResult(++reads),
            count => count >= 1,
            Bound,
            Interval,
            TestContext.Current.CancellationToken);

        read.ShouldBe(1);
        reads.ShouldBe(1);
    }

    [Fact]
    public async Task A_state_that_never_arrives_answers_the_last_one_read_once_the_bound_has_passed()
    {
        var clock = TimeProvider.System.GetTimestamp();

        var read = await Eventually.UntilAsync(
            _ => Task.FromResult(6),
            count => count == 7,
            TimeSpan.FromMilliseconds(200),
            Interval,
            TestContext.Current.CancellationToken);

        read.ShouldBe(6);
        TimeProvider.System.GetElapsedTime(clock).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200));
    }
}
