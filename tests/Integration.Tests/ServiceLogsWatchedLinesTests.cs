namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #678's review: a test watches a service's log from the moment it asks until it disposes the watch, and sees every line
/// of that service in the order logged and none of another service's, and finds the entry a line of its own belongs to.
/// The lines are shaped as a host's console writes them to its resource log: a timestamp, then the entry's level in
/// colours and its category, then the message and an exception's lines indented. Read from lines alone; no app is started.
/// </summary>
[Trait("Scope", "Platform")]
public class ServiceLogsWatchedLinesTests
{
    private const string Stamp = "2026-12-09T16:32:45.1240000Z ";
    private const string Warn = Stamp + "\u001B[1m\u001B[33mwarn\u001B[39m\u001B[22m\u001B[49m: Some.Store[1]";
    private const string Info = Stamp + "\u001B[40m\u001B[32minfo\u001B[39m\u001B[22m\u001B[49m: Other.Category[0]";
    private const string Fail = Stamp + "\u001B[41m\u001B[30mfail\u001B[39m\u001B[22m\u001B[49m: Some.Command[20102]";

    private static readonly DateTimeOffset First = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_watch_keeps_the_services_lines_from_its_start_to_its_end_in_order()
    {
        var logs = ServiceLogs.Unwatched();
        logs.Record("compliance", "before the watch", First);

        var watch = logs.WatchLines("compliance");
        using (watch)
        {
            logs.Record("compliance", "first", First.AddSeconds(1));
            logs.Record("learning", "another service's line", First.AddSeconds(1));
            logs.Record("compliance", "second", First.AddSeconds(2));
        }

        logs.Record("compliance", "after the watch", First.AddSeconds(3));

        watch.Lines.ShouldBe(["first", "second"]);
    }

    [Fact]
    public void Two_watches_of_one_service_each_keep_its_lines()
    {
        var logs = ServiceLogs.Unwatched();

        using var first = logs.WatchLines("compliance");
        using var second = logs.WatchLines("compliance");
        logs.Record("compliance", "a line", First);

        first.Lines.ShouldBe(["a line"]);
        second.Lines.ShouldBe(["a line"]);
    }

    [Fact]
    public void The_entry_naming_the_parts_runs_from_its_header_to_the_next_entry_without_the_console_colours()
    {
        var logs = ServiceLogs.Unwatched();
        using var watch = logs.WatchLines("compliance");
        string[] lines =
        [
            Info,
            Stamp + "      an earlier message naming 55P03 alone",
            Fail,
            Stamp + "      Failed executing DbCommand (5,003ms) [Parameters=[@p0='?']]",
            Warn,
            Stamp + "      A hold in pharmacy P-1 waited past its lock timeout (SqlState 55P03).",
            Stamp + "         at Some.Store.HoldAsync()",
            Info,
            Stamp + "      a later message naming P-1 and 55P03",
        ];

        foreach (var line in lines)
        {
            logs.Record("compliance", line, First);
        }

        var entry = watch.EntryNaming("55P03", "P-1").ShouldNotBeNull();

        entry.ShouldBe([
            Stamp + "warn: Some.Store[1]",
            Stamp + "      A hold in pharmacy P-1 waited past its lock timeout (SqlState 55P03).",
            Stamp + "         at Some.Store.HoldAsync()",
        ]);
    }

    [Fact]
    public void An_entry_on_one_line_is_that_line()
    {
        var logs = ServiceLogs.Unwatched();
        using var watch = logs.WatchLines("compliance");

        logs.Record("compliance", Stamp + "info: Other.Category[0] a message", First);
        logs.Record("compliance", Stamp + "warn: Some.Store[1] A hold in pharmacy P-1 waited (SqlState 55P03).", First);
        logs.Record("compliance", Stamp + "info: Other.Category[0] another message", First);

        watch.EntryNaming("55P03", "P-1").ShouldBe([
            Stamp + "warn: Some.Store[1] A hold in pharmacy P-1 waited (SqlState 55P03).",
        ]);
    }

    [Fact]
    public void No_entry_is_found_where_no_line_names_every_part()
    {
        var logs = ServiceLogs.Unwatched();
        using var watch = logs.WatchLines("compliance");

        logs.Record("compliance", Warn, First);
        logs.Record("compliance", Stamp + "      a message naming 55P03 alone", First);
        logs.Record("compliance", Stamp + "      a message naming P-1 alone", First);

        watch.EntryNaming("55P03", "P-1").ShouldBeNull();
    }
}
