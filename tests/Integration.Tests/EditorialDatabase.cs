using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What a test does in the editorial database itself: hold a version's rows so concurrent requests wait on them, see
/// that they wait and that PostgreSQL ended a race as a deadlock, and publish a version before the API can (#18).
/// </summary>
internal static class EditorialDatabase
{
    // Every backend the gate holds back, directly or behind another, whoever sent it: pg_blocking_pids names the holders
    // of a conflicting lock and the earlier waiters in the same lock's queue, a table's included. Only for the waits of
    // EditorialSnapshotRacesTests, whose requests have only read when they reach the gate (#561 Q1, decided B).
    private const string BlockedOnTable =
        """
        WITH RECURSIVE behind(pid) AS (
            SELECT activity.pid FROM pg_stat_activity activity WHERE @gate = ANY(pg_blocking_pids(activity.pid))
            UNION
            SELECT activity.pid FROM pg_stat_activity activity JOIN behind ON behind.pid = ANY(pg_blocking_pids(activity.pid))
        )
        SELECT count(*) FROM behind
        """;

    public static async Task<string> ConnectionStringAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        return await aspire.App.GetConnectionStringAsync("editorial-database", cancellationToken)
            ?? throw new InvalidOperationException("The editorial database has no connection string.");
    }

    /// <summary>
    /// Opens a transaction that holds the version's row, its chapters', its questions' and their options' rows, so every
    /// request that writes the version or anything beneath it waits after it has loaded the version until the
    /// transaction ends. Disposing the gate closes its connection.
    /// </summary>
    public static Task<VersionLock> LockVersionAsync(
        string connectionString,
        Guid id,
        CancellationToken cancellationToken) =>
        LockAsync(
            connectionString,
            id,
            "FOR UPDATE",
            [
                "SELECT 1 FROM editorial.course_version_chapters WHERE course_version_id = @id FOR UPDATE",
                "SELECT 1 FROM editorial.course_version_questions WHERE course_version_id = @id FOR UPDATE",
                "SELECT 1 FROM editorial.course_version_answer_options WHERE question_id IN (SELECT id FROM editorial.course_version_questions WHERE course_version_id = @id) FOR UPDATE",
            ],
            cancellationToken);

    /// <summary>
    /// Opens a transaction that holds the version's row alone, FOR NO KEY UPDATE: a request writes the rows beneath it,
    /// whose keys to the version may still check the row (FOR KEY SHARE), and then waits to update the version. Which of
    /// the requests that wait updates the version first once the gate ends is not promised: PostgreSQL does not serve
    /// its lock queue strictly in order, so a test that takes this gate accepts either order.
    /// </summary>
    public static Task<VersionLock> LockVersionRowAsync(
        string connectionString,
        Guid id,
        CancellationToken cancellationToken) =>
        LockAsync(connectionString, id, "FOR NO KEY UPDATE", [], cancellationToken);

    /// <summary>
    /// Opens a transaction that holds the given chapters' rows alone, so a request that writes one of them waits on it
    /// until the transaction ends, after it has written what it writes before. Disposing the gate closes its connection.
    /// </summary>
    public static async Task<VersionLock> LockChaptersAsync(
        string connectionString,
        Guid[] chapters,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var rows = new NpgsqlCommand(
                "SELECT count(*) FROM (SELECT 1 FROM editorial.course_version_chapters WHERE id = ANY(@ids) FOR UPDATE) AS locked",
                connection,
                transaction))
            {
                rows.Parameters.AddWithValue("ids", chapters);
                (await rows.ExecuteScalarAsync(cancellationToken)).ShouldBe((long)chapters.Length);
            }

            return new VersionLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Holds the republish's advisory lock (ADR 0019) on a session of the test's own, as another run would, so a republish
    /// asked for meanwhile is refused as running. The key is Editorial's <c>EditorialRepublishLock.Key</c>, the ASCII of
    /// "Republis"; the module's Infrastructure is not referenced. The connection is not pooled, so disposing it ends the
    /// session and the lock: a pooled one would go back to the pool with its session, and the lock, still held. Every
    /// request that republishes is refused while it is held, so only a test in <see cref="EditorialDrafts"/> may take it.
    /// </summary>
    public static async Task<NpgsqlConnection> HoldRepublishLockAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var locked = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
            locked.Parameters.AddWithValue("key", 0x5265_7075_626C_6973L);
            (await locked.ExecuteScalarAsync(cancellationToken)).ShouldBe(
                true,
                "no republish may run while the test takes its lock");
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Polls <c>pg_locks</c> until no session of the editorial database holds the republish's advisory lock, and fails
    /// the test when one still does after ten seconds. It only looks, so it takes nothing a run could be refused for. A
    /// session that ends releases the lock once PostgreSQL has ended its backend, a moment after the client closed it.
    /// </summary>
    public static async Task WaitUntilRepublishLockIsFreeAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        // Not pooled: a pooled connection could be the very one that holds the lock, idle in the test's pool, and
        // Npgsql's reset as it is reused (which unlocks everything) would release the lock this is to look for.
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*) FROM pg_locks
            WHERE locktype = 'advisory' AND objsubid = 1 AND granted
              AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
              AND ((classid::bigint << 32) | objid::bigint) = @key
            """,
            connection);
        command.Parameters.AddWithValue("key", 0x5265_7075_626C_6973L);

        var started = TimeProvider.System.GetTimestamp();
        var held = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        while (held > 0 && TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            held = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }

        held.ShouldBe(0L, "a session still holds the republish's lock ten seconds after the run released it");
    }

    /// <summary>
    /// Opens a transaction that locks the answer options' table against writes (SHARE): a request that adds or changes
    /// options waits there, after everything it writes before them, until the transaction ends. Reads go on. It holds
    /// every version's options, so only a test in <see cref="EditorialDrafts"/> may take it. Disposing the gate closes
    /// its connection.
    /// </summary>
    public static async Task<VersionLock> LockAnswerOptionsAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var locked = new NpgsqlCommand(
                "LOCK TABLE editorial.course_version_answer_options IN SHARE MODE",
                connection,
                transaction))
            {
                await locked.ExecuteNonQueryAsync(cancellationToken);
            }

            return new VersionLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Polls the editorial database until the given number of backends wait for the gate's rows or keys, directly or
    /// behind each other through rows and keys, and fails the test when they do not within 30 seconds. A backend counts
    /// only when it waits for a row, transaction or key the gate holds, or for one a backend already counted holds
    /// (#561): a second request that waits for a row behind the first is blocked by the first, not by the gate. A backend
    /// queued on a table, the gate's or a counted request's, is never counted, whoever sent it. For a gate that locks a
    /// whole table, count one version's requests with the overload below.
    /// </summary>
    public static Task WaitUntilBlockedAsync(
        string connectionString,
        VersionLock gate,
        int expected,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        return WaitUntilAsync(connectionString, GateWaiters.BehindRowsAndKeys, gate, null, expected, cancellationToken);
    }

    /// <summary>
    /// For a gate that locks a whole table, counting only the requests for <paramref name="version"/>: the first must
    /// have updated the version's row before it waits for the gate (it holds the transaction that is the row's
    /// <c>xmax</c>), and the others wait behind it through rows and keys (#492, #561). A request for another version, of
    /// a test class that runs alongside, waits at the same gate but is not counted, nor is a session queued on a table
    /// behind a counted request.
    /// </summary>
    public static Task WaitUntilBlockedAsync(
        string connectionString,
        VersionLock gate,
        Guid version,
        int expected,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        Ensure.That(version).IsNotEmpty();
        return WaitUntilAsync(connectionString, GateWaiters.BehindVersion, gate, version, expected, cancellationToken);
    }

    /// <summary>
    /// Polls the editorial database until the given number of backends wait for a gate that locks a whole table, directly
    /// or behind each other, and fails the test when they do not within 30 seconds. It counts every backend on the table,
    /// whoever sent it: the requests it is for have only read when they reach the gate, and nothing in the database ties
    /// such a load to the test's version. That is why <see cref="EditorialTableGates"/>, the only collection that may call
    /// it, runs alone; a load by Editorial's own consumers for another version (a content or test-definition release that
    /// Catalog, Learning or Assessment asked for) can still be counted there. Counting every backend, rather than naming
    /// the version's load in production, was the developer's decision on #561 Q1 (B).
    /// </summary>
    public static Task WaitUntilBlockedOnTableAsync(
        string connectionString,
        VersionLock gate,
        int expected,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        return WaitUntilAsync(connectionString, BlockedOnTable, gate, null, expected, cancellationToken);
    }

    /// <summary>
    /// The editorial database's <c>deadlock_timeout</c> (<c>SHOW deadlock_timeout</c>, read as an interval): how long a
    /// backend waits for a lock before PostgreSQL checks it, once, for a deadlock.
    /// </summary>
    public static async Task<TimeSpan> DeadlockTimeoutAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT current_setting('deadlock_timeout')::interval", connection);
        return (TimeSpan)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("The editorial database has no deadlock_timeout."));
    }

    /// <summary>The deadlocks PostgreSQL has detected in the editorial database since its statistics were reset.</summary>
    public static async Task<long> DeadlocksAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT deadlocks FROM pg_stat_database WHERE datname = current_database()",
            connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>
    /// The editorial database's deadlock count once it has settled: the same over two seconds. A backend reports a
    /// deadlock when it next goes idle, so a count read straight after another round or test may still rise for a
    /// deadlock that happened before this round; read it settled before a round whose deadlock is to be counted.
    /// </summary>
    public static async Task<long> SettledDeadlocksAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        var deadlocks = await DeadlocksAsync(connectionString, cancellationToken);
        var stableSince = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(stableSince) < TimeSpan.FromSeconds(2))
        {
            TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(
                TimeSpan.FromSeconds(30),
                "the editorial database's deadlock count never settled");
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            var now = await DeadlocksAsync(connectionString, cancellationToken);
            if (now != deadlocks)
            {
                deadlocks = now;
                stableSince = TimeProvider.System.GetTimestamp();
            }
        }

        return deadlocks;
    }

    /// <summary>
    /// Polls the editorial database's deadlock count until it rose above the given one, and fails the test when it does
    /// not within 30 seconds. A backend reports its statistics when it goes idle, up to about ten seconds late.
    /// </summary>
    public static async Task ShouldHaveDeadlockedSinceAsync(
        string connectionString,
        long before,
        CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        var deadlocks = await DeadlocksAsync(connectionString, cancellationToken);
        while (deadlocks <= before && TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            deadlocks = await DeadlocksAsync(connectionString, cancellationToken);
        }

        deadlocks.ShouldBeGreaterThan(
            before,
            "no round ended in a deadlock, so the test never exercised the path it guards");
    }

    /// <summary>
    /// Publishing through the API needs submitting and publishing (#18), which need approved questions (#16) and a
    /// blueprint (#17). Until then a test publishes the version in its own database; #18 replaces this seed with the
    /// real submit and publish calls.
    /// </summary>
    public static async Task SeedPublishedAsync(
        string connectionString,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE editorial.course_versions SET status = 'Published' WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", id);

        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// Clears the reviewer's name of an approved question, as an approval recorded before #205 kept none: the question
    /// stays approved, by its person and at its time.
    /// </summary>
    public static async Task ForgetReviewerNameAsync(
        string connectionString,
        Guid question,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE editorial.course_version_questions SET reviewed_by_name = NULL WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", question);

        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// Clears the returner's name of a return, as a return recorded before #220 kept none: the record keeps its version,
    /// person, time and reason.
    /// </summary>
    public static async Task ForgetReturnerNameAsync(
        string connectionString,
        Guid returnId,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE editorial.course_version_returns SET returned_by_name = NULL WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", returnId);

        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
    }

    /// <summary>
    /// A writer that has taken the number but not committed: the handler's check does not see it, and an INSERT of the
    /// same number waits on it. It inserts a bare draft of the course with that number in a transaction it leaves
    /// open; committing the gate keeps the row, disposing it uncommitted drops it.
    /// </summary>
    public static async Task<VersionLock> HoldVersionNumberAsync(
        string connectionString,
        Guid courseId,
        int number,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var insert = new NpgsqlCommand(
                """
                INSERT INTO editorial.course_versions (id, course_id, number, title, status, created_by, blueprint_questions, blueprint_passing_score, blueprint_validity_months)
                VALUES (@id, @course, @number, 'Gate', 'Draft', @person, 1, 80, 12)
                """,
                connection,
                transaction))
            {
                insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
                insert.Parameters.AddWithValue("course", courseId);
                insert.Parameters.AddWithValue("number", number);
                insert.Parameters.AddWithValue("person", Guid.CreateVersion7());
                (await insert.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
            }

            return new VersionLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>How many of the course's versions carry the number, committed.</summary>
    public static async Task<long> CountVersionsNumberedAsync(
        string connectionString,
        Guid courseId,
        int number,
        CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM editorial.course_versions WHERE course_id = @course AND number = @number",
            connection);
        command.Parameters.AddWithValue("course", courseId);
        command.Parameters.AddWithValue("number", number);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    private static async Task<VersionLock> LockAsync(
        string connectionString,
        Guid id,
        string versionLock,
        string[] beneath,
        CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var version = new NpgsqlCommand(
                $"SELECT 1 FROM editorial.course_versions WHERE id = @id {versionLock}",
                connection,
                transaction))
            {
                version.Parameters.AddWithValue("id", id);
                (await version.ExecuteScalarAsync(cancellationToken)).ShouldNotBeNull();
            }

            foreach (var sql in beneath)
            {
                await using var rows = new NpgsqlCommand(sql, connection, transaction);
                rows.Parameters.AddWithValue("id", id);
                await rows.ExecuteNonQueryAsync(cancellationToken);
            }

            return new VersionLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task WaitUntilAsync(
        string connectionString,
        string blockedBehindGate,
        VersionLock gate,
        Guid? version,
        int expected,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(blockedBehindGate, connection);
        command.Parameters.AddWithValue("gate", gate.ProcessId);
        if (version is { } versionId)
        {
            command.Parameters.AddWithValue("version", versionId);
        }

        var blocked = 0L;
        while (blocked < expected)
        {
            if (timeout.IsCancellationRequested)
            {
                blocked.ShouldBe(expected, "the concurrent requests never waited for the lock on the version");
            }

            blocked = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
            if (blocked < expected)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }
        }

        blocked.ShouldBe(expected);
    }
}
