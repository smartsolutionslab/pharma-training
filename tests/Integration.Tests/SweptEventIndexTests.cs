using Aspire.Hosting.Testing;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The partial indexes the announcement sweeps of earlier releases read through (#277, #337, docs/adr/0016) are dropped
/// concurrently by the MigrationRunner now that no sweep is left (#732), so the replicas still running during a rolling
/// deploy never wait for it; and a second run waits at the migration gate without holding up a concurrent build of the
/// first. Run against the Aspire PostgreSQL, in databases each test makes and drops again, through the MigrationRunner as
/// a service's init container runs it.
/// </summary>
[Trait("Module", "Assessment")]
[Trait("Module", "Learning")]
public sealed class SweptEventIndexTests(AspireFixture aspire) : IAsyncDisposable
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private readonly List<string> databases = [];

    /// <summary>Planted as the release before #732 builds it, valid or left invalid by a build that failed.</summary>
    [Theory]
    [InlineData("learning", "content_completed", true)]
    [InlineData("learning", "content_completed", false)]
    [InlineData("learning", "session_started", true)]
    [InlineData("assessment", "attempt_submitted", true)]
    [InlineData("assessment", "examination_passed", true)]
    [InlineData("assessment", "examination_exhausted", true)]
    public async Task An_index_a_sweep_of_an_earlier_release_read_is_gone_after_one_run(
        string module,
        string storedType,
        bool valid)
    {
        var administrator = await DatabaseAsync();
        var index = SweptEventIndex.NameOf(storedType);
        await RunTheMigrationRunnerAsync(module, administrator);
        await ExecuteAsync(
            administrator,
            $"create index concurrently if not exists {index} on {module}.mt_events (timestamp) where type = '{storedType}'");
        await ExecuteAsync(
            administrator,
            $"update pg_catalog.pg_index set indisvalid = {valid} where indexrelid = '{module}.{index}'::regclass");

        var dropping = await RunTheMigrationRunnerAsync(module, administrator);

        dropping.ShouldContain(
            $"Dropping the index {index}",
            Case.Sensitive,
            $"The run did not log the drop:\n{dropping}");
        (await IndexesAsync(administrator, module)).ShouldNotContain(index);
    }

    /// <summary>
    /// A concurrent build waits for every transaction of its database whose snapshot is older than its own, a statement
    /// still running included. A second replica's runner waiting at the gate must not be one, or the first runner's build
    /// waits for the second, which waits for the first to leave the gate: both init containers hang.
    /// </summary>
    [Fact]
    public async Task A_concurrent_index_build_finishes_while_a_second_run_waits_at_the_migration_gate()
    {
        var administrator = await DatabaseAsync();
        await ExecuteAsync(administrator, "create table probe_events (stored_at timestamptz not null)");
        var first = await MigrationGate.EnterAsync(administrator, TestContext.Current.CancellationToken);
        Task<MigrationGate> second;
        try
        {
            second = MigrationGate.EnterAsync(administrator, TestContext.Current.CancellationToken);
            await WaitUntilAsync(
                async () => await GateSessionsAsync(administrator) >= 2,
                "The second run did not reach the gate",
                TestContext.Current.CancellationToken);
            second.IsCompleted.ShouldBeFalse("The second run entered the gate while the first held it; the test proves nothing.");

            var impatient = new NpgsqlConnectionStringBuilder(administrator) { CommandTimeout = 15 }.ConnectionString;
            await Should.NotThrowAsync(
                () => ExecuteAsync(
                    impatient,
                    "create index concurrently ix_probe_events_stored_at on probe_events (stored_at)"),
                "A concurrent index build did not finish within 15 s while a second run waited at the migration gate.");
        }
        finally
        {
            await first.DisposeAsync();
        }

        await using var entered = await second;
    }

    /// <summary>
    /// The index of a type no sweep reads any more (#709) is dropped concurrently and after Marten's own changes:
    /// Marten would drop it with a plain <c>drop index</c>, which waits for every session that read the event table and
    /// holds up each read and append that comes after it.
    /// </summary>
    [Fact]
    public async Task A_retired_swept_event_index_is_dropped_without_blocking_the_event_table()
    {
        var administrator = await DatabaseAsync();
        var index = SweptEventIndex.NameOf("attempt_submitted");
        await RunTheMigrationRunnerAsync("assessment", administrator);
        await ExecuteAsync(
            administrator,
            $"create index {index} on assessment.mt_events (timestamp) where type = 'attempt_submitted'");
        await using (var idle = await IdleInATransactionAsync(
            administrator,
            "begin; select count(*) from assessment.mt_events"))
        {
            var run = MigrationRunnerProcess.RunAsync(
                "assessment",
                administrator,
                string.Empty,
                new Dictionary<string, string> { [IndexLockTimeout.Setting] = "00:00:05" },
                TestContext.Current.CancellationToken);
            await WaitUntilAsync(
                () => WaitsToDropAsync(administrator, index),
                $"The run did not wait to drop {index} behind the open transaction",
                TestContext.Current.CancellationToken);

            await Should.NotThrowAsync(
                () => ExecuteAsync(
                    administrator,
                    "set lock_timeout = '1s'; select count(*) from assessment.mt_events; begin; lock table assessment.mt_events in row exclusive mode; commit"),
                "A read and an append waited behind the drop of the retired index.");
            var (exitCode, output) = await run;
            exitCode.ShouldNotBe(0, $"The run ended well although it could not drop {index}:\n{output}");
            output.ShouldContain(
                $"Dropping the index {index}",
                Case.Sensitive,
                $"The run did not log the drop before it waited:\n{output}");
        }

        await RunTheMigrationRunnerAsync("assessment", administrator);

        var indexes = await IndexesAsync(administrator, "assessment");
        indexes.ShouldNotContain(index);
        indexes.ShouldNotContain(SweptEventIndex.NameOf("examination_exhausted"));
    }

    /// <summary>
    /// A second run waits at the gate on the <see cref="TimeProvider"/> it is given (#351), so a test drives its tries, and
    /// logs once, not per try, that it waits, so an init container's log says why it has not started yet.
    /// </summary>
    [Fact]
    public async Task A_second_run_waits_at_the_migration_gate_on_its_time_provider_and_logs_it_once()
    {
        var administrator = await DatabaseAsync();
        var time = new TimerCountingTimeProvider();
        var logger = new FakeLogger();
        var first = await MigrationGate.EnterAsync(administrator, TestContext.Current.CancellationToken);
        Task<MigrationGate> second;
        try
        {
            second = MigrationGate.EnterAsync(administrator, logger, time, TestContext.Current.CancellationToken);
            for (var tries = 1; tries <= 3; tries++)
            {
                var timers = tries;
                await WaitUntilAsync(
                    () => Task.FromResult(time.Timers >= timers),
                    $"The second run did not wait for its try {timers + 1} on the time provider it was given",
                    TestContext.Current.CancellationToken);
                time.Advance(TimeSpan.FromSeconds(1));
            }

            second.IsCompleted.ShouldBeFalse("The second run entered the gate while the first held it.");
        }
        finally
        {
            await first.DisposeAsync();
        }

        await WaitUntilAsync(
            () =>
            {
                time.Advance(TimeSpan.FromSeconds(1));
                return Task.FromResult(second.IsCompleted);
            },
            "The second run did not enter the gate once the first had left",
            TestContext.Current.CancellationToken);
        await using var entered = await second;
        logger.Collector.GetSnapshot().Count(record => record.Message.Contains(
            "Waiting for another run at the migration gate",
            StringComparison.Ordinal))
            .ShouldBe(
                1,
                $"The second run must log once that it waits; it logged:\n{string.Join('\n', logger.Collector.GetSnapshot().Select(record => record.Message))}");
    }

    public async ValueTask DisposeAsync()
    {
        var server = await ServerAsync();
        foreach (var database in databases)
        {
            await ExecuteAsync(server, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        }
    }

    /// <summary>Runs the MigrationRunner to a successful end and answers everything it printed.</summary>
    private static async Task<string> RunTheMigrationRunnerAsync(
        string module,
        string administrator)
    {
        // No module role: the runner ensures one only when given its connection string.
        var (exitCode, output) = await MigrationRunnerProcess.RunAsync(
            module,
            administrator,
            string.Empty,
            TestContext.Current.CancellationToken);
        exitCode.ShouldBe(0, $"The MigrationRunner failed for {module}:\n{output}");
        return output;
    }

    private static async Task<List<string>> IndexesAsync(
        string connectionString,
        string schema)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "select indexname from pg_catalog.pg_indexes where schemaname = @schema and tablename = 'mt_events'",
            connection);
        command.Parameters.AddWithValue("schema", schema);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        List<string> indexes = [];
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            indexes.Add(reader.GetString(0));
        }

        return indexes;
    }

    /// <summary>Reads the condition again until it holds, and fails naming <paramref name="what"/> once <see cref="WaitTimeout"/> has passed.</summary>
    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string what,
        CancellationToken cancellationToken)
    {
        var held = await Eventually.UntilAsync(
            _ => condition(),
            holds => holds,
            WaitTimeout,
            PollInterval,
            cancellationToken);
        held.ShouldBeTrue($"{what} within {WaitTimeout.TotalSeconds} s.");
    }

    /// <summary>A session that ran <paramref name="transaction"/> and stays idle in it until it is disposed.</summary>
    private static async Task<NpgsqlConnection> IdleInATransactionAsync(
        string connectionString,
        string transaction)
    {
        var idle = new NpgsqlConnection(connectionString);
        await idle.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(transaction, idle);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return idle;
    }

    /// <summary>The sessions of the database that have asked for the migration gate's lock, the one holding it included.</summary>
    private static async Task<long> GateSessionsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "select count(*) from pg_catalog.pg_stat_activity where datname = pg_catalog.current_database() and query like '%advisory_lock(%' and pid <> pg_catalog.pg_backend_pid()",
            connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Whether a session of the database waits for a lock while it drops the index.</summary>
    private static async Task<bool> WaitsToDropAsync(
        string connectionString,
        string index)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "select exists (select 1 from pg_catalog.pg_stat_activity where datname = pg_catalog.current_database() and wait_event_type = 'Lock' and query ilike '%drop index%' || @index || '%' and pid <> pg_catalog.pg_backend_pid())",
            connection);
        command.Parameters.AddWithValue("index", index);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) is true;
    }

    private static async Task ExecuteAsync(
        string connectionString,
        string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The server's administrator connection string, Aspire's, without pooling.</summary>
    private async Task<string> ServerAsync()
    {
        var connectionString = await aspire.App.GetConnectionStringAsync(
            "postgres",
            TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("The PostgreSQL server has no connection string.");
        return new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
    }

    /// <summary>A database of the test's own, as a module's is; dropped after the test.</summary>
    private async Task<string> DatabaseAsync()
    {
        var server = await ServerAsync();
        var database = $"probe_{Guid.CreateVersion7():N}";
        await ExecuteAsync(server, $"CREATE DATABASE {database}");
        databases.Add(database);
        return new NpgsqlConnectionStringBuilder(server) { Database = database }.ConnectionString;
    }
}
