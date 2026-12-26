using Aspire.Hosting.Testing;
using Npgsql;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.LearningDatabase;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The backfill of #679 (<c>AddAnnouncedSessionStarts</c>, docs/adr/0016): every session start stored before the
/// release counts as announced, so the sweep of starts, which releases before #732 ran, never announces one of them again,
/// days late, and a start lost before the release stays lost; it marks no other stored event. Run against the
/// Aspire PostgreSQL, in databases each test makes and drops again, through the MigrationRunner as a service's init container runs it: a first run makes
/// Learning's tables, the test plants what the release before leaves behind (a session's stream holding its start and
/// its completion, neither marked) and forgets that the backfill was applied, and a second run applies it as the
/// release's deploy would.
/// </summary>
[Trait("Module", "Learning")]
public sealed class AnnouncedSessionStartsBackfillTests(AspireFixture aspire) : IAsyncDisposable
{
    /// <summary>The end of the backfill's migration id, after its timestamp.</summary>
    private const string Backfill = "_AddAnnouncedSessionStarts";

    private readonly List<string> databases = [];

    [Fact]
    public async Task The_backfill_marks_a_session_start_stored_before_it_as_announced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await DatabaseAsync();
        var stored = await StoredBeforeTheBackfillAsync(database);

        var forgotten = await RunTheBackfillAgainAsync(database);

        (await CountAnnouncedAsync(database, stored.Session, stored.StartVersion, cancellationToken)).ShouldBe(
            1,
            $"The session start stored before the backfill has no marker, so the sweep of starts would announce it again; the second run applied {forgotten} migration(s) ending in {Backfill}.");
    }

    [Fact]
    public async Task The_backfill_marks_no_other_stored_event()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = await DatabaseAsync();
        var stored = await StoredBeforeTheBackfillAsync(database);

        await RunTheBackfillAgainAsync(database);

        (await CountAnnouncedAsync(database, stored.Session, stored.CompletionVersion, cancellationToken)).ShouldBe(
            0,
            "The backfill of session starts marked a stored completion, which the sweep of completions then never announces.");
    }

    public async ValueTask DisposeAsync()
    {
        var server = await ServerAsync();
        foreach (var database in databases)
        {
            await ExecuteAsync(server, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        }
    }

    /// <summary>
    /// Makes Learning's tables with a first run and plants a session's stream as the release before leaves it: its start
    /// at version 1 and its completion at version 2, neither marked.
    /// </summary>
    private static async Task<StoredSession> StoredBeforeTheBackfillAsync(string database)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await RunTheMigrationRunnerAsync(database);
        var session = Guid.CreateVersion7();
        var learner = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        var courseVersion = Guid.CreateVersion7();
        var now = TimeProvider.System.GetUtcNow();

        var plantedSessionStarted = new PlantedSessionStarted(
            session,
            learner,
            course,
            courseVersion,
            [Guid.CreateVersion7()],
            [],
            [],
            now.AddHours(-2));
        var startVersion = await PlantStartAsync(database, plantedSessionStarted, cancellationToken);
        var completionVersion = await PlantCompletionAsync(
            database,
            new PlantedContentCompleted(session, learner, course, courseVersion, now.AddHours(-1)),
            cancellationToken);

        (startVersion, completionVersion).ShouldBe(
            (1L, 2L),
            "The planted stream is not a start followed by its completion.");
        (await CountAnnouncedAsync(database, session, startVersion, cancellationToken)).ShouldBe(
            0,
            "The planted start is marked before the backfill ran again; the test proves nothing.");
        (await CountAnnouncedAsync(database, session, completionVersion, cancellationToken)).ShouldBe(
            0,
            "The planted completion is marked before the backfill ran again; the test proves nothing.");
        return new StoredSession(session, startVersion, completionVersion);
    }

    /// <summary>
    /// Forgets that the backfill was applied, as a database of the release before never applied it, and runs the
    /// MigrationRunner again, which applies it; answers how many applied migrations it forgot.
    /// </summary>
    private static async Task<int> RunTheBackfillAgainAsync(string database)
    {
        await using var connection = new NpgsqlConnection(database);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """delete from learning."__EFMigrationsHistory" where right("MigrationId", char_length(@backfill)) = @backfill""",
            connection);
        command.Parameters.AddWithValue("backfill", Backfill);
        var forgotten = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        await RunTheMigrationRunnerAsync(database);
        return forgotten;
    }

    /// <summary>Runs the MigrationRunner for Learning to a successful end.</summary>
    private static async Task RunTheMigrationRunnerAsync(string administrator)
    {
        // No module role: the runner ensures one only when given its connection string.
        var (exitCode, output) = await MigrationRunnerProcess.RunAsync(
            "learning",
            administrator,
            string.Empty,
            TestContext.Current.CancellationToken);
        exitCode.ShouldBe(0, $"The MigrationRunner failed for learning:\n{output}");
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

    /// <summary>The planted session's stream and the versions its start and its completion are stored at.</summary>
    private sealed record StoredSession(
        Guid Session,
        long StartVersion,
        long CompletionVersion);
}
