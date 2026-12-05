namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Reads a state again until it is the one a test expects, within a bound (#608). What one service learns from another's
/// event arrives a moment after the event was sent, so a single read can come before the event was handled. Answers the
/// last state read, whether or not it was the expected one, so the test's own assertion names what was there.
/// </summary>
public static class Eventually
{
    public static async Task<T> UntilAsync<T>(
        Func<CancellationToken, Task<T>> read,
        Func<T, bool> expected,
        TimeSpan within,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        Ensure.That(read).IsNotNull();
        Ensure.That(expected).IsNotNull();

        var started = TimeProvider.System.GetTimestamp();
        var state = await read(cancellationToken);
        while (!expected(state) && TimeProvider.System.GetElapsedTime(started) < within)
        {
            await Task.Delay(interval, cancellationToken);
            state = await read(cancellationToken);
        }

        return state;
    }
}
