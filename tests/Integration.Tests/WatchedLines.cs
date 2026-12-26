using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Every line one service logs while a test watches it, in the order the service logged them
/// (<see cref="ServiceLogs.WatchLines"/>), for a test that looks for what a request of its own made the host log. The
/// colours the console logger writes around an entry's level are taken out, so a warning's header reads
/// <c>warn: Category[EventId]</c>. Disposing it ends the watch; the lines kept so far stay readable.
/// </summary>
public sealed partial class WatchedLines : IDisposable
{
    // What the console logger starts an entry with: its level, then the category (warn: Category[EventId]).
    private static readonly string[] EntryHeaders = ["trce: ", "dbug: ", "info: ", "warn: ", "fail: ", "crit: "];

    private readonly ConcurrentQueue<string> lines = new();

    private readonly Action<WatchedLines> end;

    internal WatchedLines(
        string service,
        Action<WatchedLines> end)
    {
        Service = service;
        this.end = end;
    }

    /// <summary>The service whose lines are kept.</summary>
    public string Service { get; }

    /// <summary>The lines kept so far, in the order the service logged them.</summary>
    public IReadOnlyList<string> Lines => [.. lines];

    /// <summary>
    /// The first entry with a line naming every one of <paramref name="parts"/>, or <c>null</c> where none has: its lines
    /// from the entry's header (<c>warn: Category[EventId]</c>, the message's own line where the header holds it too) up
    /// to the next entry's header, the message and an exception's lines included.
    /// </summary>
    public IReadOnlyList<string>? EntryNaming(params string[] parts)
    {
        Ensure.That(parts).IsNotNull();

        List<string> kept = [.. lines];
        var at = kept.FindIndex(line => parts.All(part => line.Contains(part, StringComparison.Ordinal)));
        if (at < 0) return null;

        var start = at;
        while (start > 0 && !StartsAnEntry(kept[start]))
        {
            start--;
        }

        var next = at + 1;
        while (next < kept.Count && !StartsAnEntry(kept[next]))
        {
            next++;
        }

        return kept[start..next];
    }

    public void Dispose() => end(this);

    internal void Add(string content) => lines.Enqueue(Colours().Replace(content, string.Empty));

    private static bool StartsAnEntry(string line) =>
        EntryHeaders.Any(header => line.Contains(header, StringComparison.Ordinal));

    // The console's colour sequences: ESC [ parameters m.
    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex Colours();
}
