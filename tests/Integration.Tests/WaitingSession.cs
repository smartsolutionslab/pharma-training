using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A session a test opens on a database itself (#561): a connection of its own, outside the pool, with an open
/// transaction that runs the given statements, then starts one more that is expected to wait for a lock. A gate count is
/// asked only once every such session waits, so whether a session is counted never depends on when it arrived. Nothing a
/// session does is ever committed: finishing or disposing it rolls its transaction back.
/// </summary>
internal sealed class WaitingSession : IAsyncDisposable
{
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(30);

    private readonly string connectionString;

    private readonly NpgsqlConnection connection;

    private readonly NpgsqlTransaction transaction;

    private readonly NpgsqlCommand waitingCommand;

    private readonly Task<int> waiting;

    private readonly CancellationTokenSource cancel;

    private bool finished;

    private WaitingSession(
        string connectionString,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        NpgsqlCommand waitingCommand,
        Task<int> waiting,
        CancellationTokenSource cancel)
    {
        this.connectionString = connectionString;
        this.connection = connection;
        this.transaction = transaction;
        this.waitingCommand = waitingCommand;
        this.waiting = waiting;
        this.cancel = cancel;
    }

    /// <summary>The session's backend, which a gate's count may or may not name.</summary>
    public int ProcessId => connection.ProcessID;

    /// <summary>
    /// Opens the session, runs <paramref name="before"/> one after the other in its transaction, then starts
    /// <paramref name="waitingStatement"/> without awaiting it. A parameter is bound to each statement that names it
    /// (<c>@name</c>).
    /// </summary>
    public static async Task<WaitingSession> StartAsync(
        string connectionString,
        IReadOnlyList<string> before,
        string waitingStatement,
        IReadOnlyDictionary<string, object> parameters,
        CancellationToken cancellationToken)
    {
        Ensure.That(connectionString).IsNotNullOrWhiteSpace();
        Ensure.That(before).IsNotNull();
        Ensure.That(waitingStatement).IsNotNullOrWhiteSpace();
        Ensure.That(parameters).IsNotNull();

        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            foreach (var sql in before)
            {
                await using var statement = Command(sql, connection, transaction, parameters);
                await statement.ExecuteNonQueryAsync(cancellationToken);
            }

            var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var waitingCommand = Command(waitingStatement, connection, transaction, parameters);
            var waiting = waitingCommand.ExecuteNonQueryAsync(cancel.Token);
            return new WaitingSession(connectionString, connection, transaction, waitingCommand, waiting, cancel);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Polls <c>pg_locks</c> until the session's backend waits for a lock it has not been granted, and fails the test when
    /// it does not within 30 seconds or its statement ended without waiting.
    /// </summary>
    public async Task WaitUntilWaitingAsync(CancellationToken cancellationToken)
    {
        var deadline = TimeProvider.System.GetUtcNow() + WaitBound;
        await using var observer = new NpgsqlConnection(connectionString);
        await observer.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = @pid AND NOT granted)",
            observer);
        command.Parameters.AddWithValue("pid", ProcessId);

        while (true)
        {
            waiting.IsCompleted.ShouldBeFalse($"the session {ProcessId} finished its statement without waiting: {waitingCommand.CommandText}");
            if ((bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false)) return;

            (TimeProvider.System.GetUtcNow() < deadline).ShouldBeTrue($"the session {ProcessId} never waited for a lock: {waitingCommand.CommandText}");
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }

    /// <summary>Awaits the statement that waited, once what it waited for has let go, and rolls the session back.</summary>
    public async Task FinishAsync(CancellationToken cancellationToken)
    {
        await waiting.WaitAsync(WaitBound, cancellationToken);
        await transaction.RollbackAsync(cancellationToken);
        finished = true;
    }

    /// <summary>
    /// Ends the session: a statement still waiting is cancelled (a test that failed before its gate let go), and the
    /// transaction is rolled back with the connection.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (!finished && !waiting.IsCompleted)
        {
            await cancel.CancelAsync();
        }

        try
        {
            await waiting;
        }
        catch (OperationCanceledException)
        {
            // Cancelled above: the statement was still waiting when the test ended.
        }
        catch (NpgsqlException)
        {
            // What the statement met is the test's to report (FinishAsync awaits it), not the cleanup's.
        }

        await waitingCommand.DisposeAsync();
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
        cancel.Dispose();
    }

    private static NpgsqlCommand Command(
        string sql,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        IReadOnlyDictionary<string, object> parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            if (sql.Contains($"@{name}", StringComparison.Ordinal))
            {
                command.Parameters.AddWithValue(name, value);
            }
        }

        return command;
    }
}
