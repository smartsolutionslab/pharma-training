using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A gate in the editorial database counts only the sessions its test started (#561): the backends that wait for the
/// gate's own rows and those behind them, or, behind the answer options' table gate, the requests of the test's version.
/// The foreign sessions here are the test's own too, placed on the lock before the count is asked, so a count that takes
/// them in fails every time: a session queued on a table the gate or the test's request holds (<c>editorial."__EFMigrationsHistory"</c>,
/// which only the migration runner writes, before the hosts start), and, at the options' gate, a request for another version (#492). Nothing the
/// sessions do is committed.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialGateWaitersTests(AspireFixture aspire)
{
    private const string ShareMigrationHistory = "LOCK TABLE editorial.\"__EFMigrationsHistory\" IN SHARE MODE";

    private const string RowExclusiveMigrationHistory = "LOCK TABLE editorial.\"__EFMigrationsHistory\" IN ROW EXCLUSIVE MODE";

    private const string HoldVersion = "SELECT 1 FROM editorial.course_versions WHERE id = @version FOR NO KEY UPDATE";

    private const string UpdateVersion = "UPDATE editorial.course_versions SET title = title WHERE id = @version";

    private const string RowExclusiveOptions = "LOCK TABLE editorial.course_version_answer_options IN ROW EXCLUSIVE MODE";

    private static readonly Uri Courses = new("/editorial/courses", UriKind.Relative);

    [Fact]
    public async Task A_row_gate_counts_its_own_waiter_not_a_session_queued_on_a_table_it_holds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var version = await CreateAsync(cancellationToken);

        await using var gate = await LockVersionRowAndMigrationHistoryAsync(
            connectionString,
            version,
            cancellationToken);
        await using var own = await WaitingSession.StartAsync(
            connectionString,
            [],
            HoldVersion,
            Version(version),
            cancellationToken);
        await using var foreign = await WaitingSession.StartAsync(
            connectionString,
            [],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await own.WaitUntilWaitingAsync(cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        await EditorialDatabase.WaitUntilBlockedAsync(connectionString, gate, 1, cancellationToken);

        await gate.RollbackAsync(cancellationToken);
        await own.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task A_row_gate_counts_its_own_waiter_not_a_session_queued_behind_its_waiter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var version = await CreateAsync(cancellationToken);

        await using var gate = await EditorialDatabase.LockVersionRowAsync(
            connectionString,
            version,
            cancellationToken);
        await using var own = await WaitingSession.StartAsync(
            connectionString,
            [RowExclusiveMigrationHistory],
            HoldVersion,
            Version(version),
            cancellationToken);
        await own.WaitUntilWaitingAsync(cancellationToken);
        await using var foreign = await WaitingSession.StartAsync(
            connectionString,
            [],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await foreign.WaitUntilWaitingAsync(cancellationToken);

        await EditorialDatabase.WaitUntilBlockedAsync(connectionString, gate, 1, cancellationToken);

        await gate.RollbackAsync(cancellationToken);
        await own.FinishAsync(cancellationToken);
        await foreign.FinishAsync(cancellationToken);
    }

    [Fact]
    public async Task The_options_gate_counts_its_versions_addition_and_removal_not_a_session_queued_behind_them()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var version = await CreateAsync(cancellationToken);
        var anotherVersion = await CreateAsync(cancellationToken);

        await using var gate = await EditorialDatabase.LockAnswerOptionsAsync(connectionString, cancellationToken);
        await using var addition = await WaitingSession.StartAsync(
            connectionString,
            [UpdateVersion, RowExclusiveMigrationHistory],
            RowExclusiveOptions,
            Version(version),
            cancellationToken);
        await addition.WaitUntilWaitingAsync(cancellationToken);
        await using var removal = await WaitingSession.StartAsync(
            connectionString,
            [],
            UpdateVersion,
            Version(version),
            cancellationToken);
        await using var queued = await WaitingSession.StartAsync(
            connectionString,
            [],
            ShareMigrationHistory,
            Nothing(),
            cancellationToken);
        await using var otherVersions = await WaitingSession.StartAsync(
            connectionString,
            [UpdateVersion],
            RowExclusiveOptions,
            Version(anotherVersion),
            cancellationToken);
        await removal.WaitUntilWaitingAsync(cancellationToken);
        await queued.WaitUntilWaitingAsync(cancellationToken);
        await otherVersions.WaitUntilWaitingAsync(cancellationToken);

        await EditorialDatabase.WaitUntilBlockedAsync(connectionString, gate, version, 2, cancellationToken);

        await gate.RollbackAsync(cancellationToken);
        await addition.FinishAsync(cancellationToken);
        await removal.FinishAsync(cancellationToken);
        await queued.FinishAsync(cancellationToken);
        await otherVersions.FinishAsync(cancellationToken);
    }

    /// <summary>A gate like <see cref="EditorialDatabase.LockVersionRowAsync"/> that also holds <c>editorial."__EFMigrationsHistory"</c> in ROW EXCLUSIVE mode.</summary>
    private static async Task<VersionLock> LockVersionRowAndMigrationHistoryAsync(
        string connectionString,
        Guid version,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(HoldVersion, connection, transaction))
            {
                row.Parameters.AddWithValue("version", version);
                (await row.ExecuteScalarAsync(cancellationToken)).ShouldNotBeNull();
            }

            await using (var history = new NpgsqlCommand(RowExclusiveMigrationHistory, connection, transaction))
            {
                await history.ExecuteNonQueryAsync(cancellationToken);
            }

            return new VersionLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static Dictionary<string, object> Version(Guid version) => new() { ["version"] = version };

    private static Dictionary<string, object> Nothing() => [];

    private async Task<Guid> CreateAsync(CancellationToken cancellationToken)
    {
        using var client = await aspire.CreateHostClientAsync("editor");
        using var created = await client.PostAsJsonAsync(
            Courses,
            new { title = $"Hygiene {Guid.CreateVersion7()}" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(cancellationToken));
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }
}
