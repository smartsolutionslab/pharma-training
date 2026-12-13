using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Compliance's side of the tests: an event sent as its publishing service's Wolverine sends it, the barriers that
/// Compliance's inbox handled it or dead-lettered it, Compliance's own tables read directly, and the gates a test holds
/// on Compliance's rows and keys, with the backends waiting behind them.
/// </summary>
internal static class ComplianceDatabase
{
    /// <summary>The exception a message the publisher check refuses is dead-lettered with.</summary>
    private const string Forged = "SmartSolutionsLab.PharmaTraining.Host.Messaging.ForgedPublisherException";

    private const string NeverWaited = "no request ever waited for the gate";

    /// <summary>
    /// Whether a backend the gate (<c>@gate</c>) blocks holds the advisory key (<c>@key</c>), granted. The key is decoded
    /// from <c>pg_locks</c> as <c>pg_advisory_xact_lock(bigint)</c> stores it, as <see cref="GateWaiters.BehindAddresses"/>
    /// does.
    /// </summary>
    private const string HoldsKeyBehindGate =
        """
        SELECT EXISTS (
            SELECT 1 FROM pg_locks locks
            WHERE locks.granted AND locks.locktype = 'advisory' AND locks.objsubid = 1
              AND locks.database = (SELECT oid FROM pg_database WHERE datname = current_database())
              AND ((locks.classid::bigint << 32) | locks.objid::bigint) = hashtextextended(@key, 0)
              AND @gate = ANY(pg_blocking_pids(locks.pid))
        )
        """;

    private static readonly TimeSpan WaitTimeout = Broker.DeliveryTimeout;
    private static readonly TimeSpan BlockedWithin = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan GatePollInterval = TimeSpan.FromMilliseconds(50);

    // Seven attempts, the waits doubling from 1 to 32 seconds, take about a minute before the dead letter.
    private static readonly TimeSpan DeadLetterTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Sends the event under a new envelope id and waits until Compliance's inbox has handled it.</summary>
    public static async Task DeliverAsync<T>(
        AspireFixture aspire,
        string type,
        T message,
        CancellationToken cancellationToken)
    {
        // A tombstoned person's membership message is dropped and its handled envelope swept (#439), maybe before a
        // poll sees it Handled, so the sweep waits until this barrier is past.
        var messageId = Guid.CreateVersion7();
        await using var pause = await ErasedPersonSweepPause.StartAsync(aspire, "compliance", type, cancellationToken);
        await SendAsync(aspire, type, message, messageId, cancellationToken);
        await WaitUntilHandledAsync(aspire, messageId, cancellationToken);
    }

    public static Task SendAsync<T>(
        AspireFixture aspire,
        string type,
        T message,
        Guid messageId,
        CancellationToken cancellationToken) =>
        Broker.SendAsync(aspire, type, message, messageId, cancellationToken);

    /// <summary>
    /// The barrier: Compliance's durable inbox marks the envelope handled once its consumer is done with it. A later
    /// message is no barrier, since a listener handles its messages in parallel.
    /// </summary>
    public static Task WaitUntilHandledAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken) =>
        InboxWait.WaitUntilHandledAsync(aspire, "compliance", messageId, cancellationToken);

    /// <summary>
    /// Waits until Compliance has given up on the envelope, after its retries (about a minute), and answers the reason
    /// its dead letter holds.
    /// </summary>
    public static async Task<string> DeadLetteredAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            await using var command = new NpgsqlCommand(
                "select exception_message from wolverine.wolverine_dead_letters where id = @id",
                connection);
            command.Parameters.AddWithValue("id", messageId);
            if (await command.ExecuteScalarAsync(cancellationToken) is string reason) return reason;

            if (TimeProvider.System.GetElapsedTime(started) >= DeadLetterTimeout)
            {
                throw new TimeoutException($"Compliance had not dead-lettered envelope {messageId} after {DeadLetterTimeout.TotalSeconds} s.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>
    /// The barrier before a scheduled retry: Compliance's consumer threw, and Wolverine rescheduled the envelope in the
    /// durable inbox (<c>Scheduled</c>), from where it loads it again for the next attempt.
    /// </summary>
    public static async Task WaitUntilScheduledForRetryAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var status = await StatusAsync(connection, messageId, cancellationToken);
            if (status == "Scheduled") return;

            if (TimeProvider.System.GetElapsedTime(started) >= WaitTimeout)
            {
                throw new TimeoutException($"Compliance's inbox held envelope {messageId} as {status ?? "nothing"}, not Scheduled for a retry, after {WaitTimeout.TotalSeconds} s.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>
    /// Waits until Compliance's inbox has handled the envelope, and fails the test at once when it was dead-lettered as
    /// forged: an envelope Wolverine loaded again from its storage (a retry, a recovery, a replay) that lost its publisher.
    /// </summary>
    public static async Task WaitUntilHandledUnlessForgedAsync(
        AspireFixture aspire,
        Guid messageId,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            var status = await StatusAsync(connection, messageId, cancellationToken);
            if (status == "Handled") return;

            var deadLetter = await DeadLetterAsync(connection, messageId, cancellationToken);
            if (deadLetter is { Type: Forged })
            {
                throw new ShouldAssertException($"Compliance dead-lettered envelope {messageId} as forged when it was loaded again: {deadLetter.Message}");
            }

            if (TimeProvider.System.GetElapsedTime(started) >= timeout)
            {
                throw new TimeoutException($"Compliance's inbox held envelope {messageId} as {status ?? "nothing"}, not Handled, after {timeout.TotalSeconds} s; its dead letter: {deadLetter?.Type ?? "none"}.");
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    /// <summary>Removes a stored course version, so an attempt that conflicted with it succeeds the next time.</summary>
    public static async Task DeleteCourseVersionAsync(
        AspireFixture aspire,
        Guid courseVersionId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "DELETE FROM compliance.course_versions WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", courseVersionId);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"Compliance stores no course version {courseVersionId}.");
    }

    /// <summary>Marks the dead letter replayable, so Wolverine delivers it again.</summary>
    public static async Task ReplayAsync(
        AspireFixture aspire,
        Guid deadLetter,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE wolverine.wolverine_dead_letters SET replayable = true WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", deadLetter);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
            1,
            $"Compliance holds no dead letter {deadLetter}.");
    }

    /// <summary>
    /// Hands a stored envelope of Compliance's durable inbox back to Wolverine as one no node has taken yet
    /// (<c>Incoming</c>, owner 0, no attempts), as a node that died while handling it leaves it; the durability agent
    /// recovers it and delivers it again.
    /// </summary>
    public static async Task ReturnToInboxAsync(
        AspireFixture aspire,
        Guid envelope,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE wolverine.wolverine_incoming_envelopes SET status = 'Incoming', owner_id = 0, attempts = 0, keep_until = NULL WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", envelope);
        (await command.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1, $"There is no stored envelope {envelope}.");
    }

    /// <summary>The rows a counting query finds for the id.</summary>
    public static async Task<long> CountAsync(
        AspireFixture aspire,
        string query,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// Opens a transaction that inserts an open assignment of the course to the learner in the pharmacy and holds it
    /// uncommitted, so a request that inserts an active assignment of that learner, pharmacy and course waits for it at
    /// the partial unique index <c>ux_assignments_active_learner_pharmacy_course</c> until the transaction ends; it reads
    /// as no assignment meanwhile. Disposing the lock rolls the row back and closes its connection.
    /// </summary>
    public static async Task<PharmacyLock> HoldActiveAssignmentAsync(
        AspireFixture aspire,
        Guid learner,
        Guid pharmacy,
        Guid course,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(aspire, cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                """
                INSERT INTO compliance.assignments
                    (id, learner_id, pharmacy_id, course_id, due_date, assigned_by, assigned_at, status, test_access, history)
                VALUES (@id, @learner, @pharmacy, @course, current_date + 30, @by, now(), 'Open', 'Available', '[]')
                """,
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("id", Guid.CreateVersion7());
                row.Parameters.AddWithValue("learner", learner);
                row.Parameters.AddWithValue("pharmacy", pharmacy);
                row.Parameters.AddWithValue("course", course);
                row.Parameters.AddWithValue("by", Guid.CreateVersion7());
                (await row.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(1);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that inserts the ending of the membership and holds it uncommitted, so a consumer that stores
    /// that ending waits for it at the primary key until the transaction ends; it reads as not ended meanwhile. Disposing
    /// the lock rolls the row back and closes its connection.
    /// </summary>
    public static async Task<PharmacyLock> HoldMembershipEndingAsync(
        AspireFixture aspire,
        Guid membership,
        Guid person,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(aspire, cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var row = new NpgsqlCommand(
                "INSERT INTO compliance.membership_endings (id, person_id, pharmacy_id) VALUES (@id, @person, @pharmacy)",
                connection,
                transaction))
            {
                row.Parameters.AddWithValue("id", membership);
                row.Parameters.AddWithValue("person", person);
                row.Parameters.AddWithValue("pharmacy", pharmacy);
                (await row.ExecuteNonQueryAsync(cancellationToken)).ShouldBe(
                    1,
                    $"Compliance stores an ending of membership {membership} already.");
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Opens a transaction that holds the person in the pharmacy (#678, docs/adr/0065): the transaction-scoped advisory
    /// lock an assignment of the person there and the end of their membership there take before they read the person's
    /// membership, so each waits for it until the transaction ends, at most its lock timeout. The key must match
    /// <c>MemberStore</c>'s, as <c>OrganisationDatabase.HoldErasurePersonAsync</c> matches <c>ErasureLocks</c>. Disposing
    /// the lock releases it and closes its connection.
    /// </summary>
    public static async Task<PharmacyLock> HoldPersonInPharmacyAsync(
        AspireFixture aspire,
        Guid person,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(aspire, cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using (var hold = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                connection,
                transaction))
            {
                hold.Parameters.AddWithValue("key", PersonInPharmacyKey(person, pharmacy));
                await hold.ExecuteNonQueryAsync(cancellationToken);
            }

            return new PharmacyLock(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Polls Compliance's database until the given number of backends wait for the gate's rows or keys, directly or
    /// behind each other through rows and keys (<see cref="GateWaiters.BehindRowsAndKeys"/>), and fails the test when they
    /// do not within 30 seconds, or when more do.
    /// </summary>
    public static async Task WaitUntilBlockedAsync(
        AspireFixture aspire,
        PharmacyLock gate,
        int expected,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        await using var connection = await OpenAsync(aspire, cancellationToken);
        var started = TimeProvider.System.GetTimestamp();
        var blocked = await CountBlockedAsync(connection, gate, cancellationToken);
        while (blocked < expected && TimeProvider.System.GetElapsedTime(started) < BlockedWithin)
        {
            await Task.Delay(GatePollInterval, cancellationToken);
            blocked = await CountBlockedAsync(connection, gate, cancellationToken);
        }

        blocked.ShouldBeGreaterThanOrEqualTo(expected, NeverWaited);
        blocked.ShouldBe(expected);
    }

    /// <summary>The backends waiting for the gate's rows or keys now, directly or behind each other (<see cref="GateWaiters.BehindRowsAndKeys"/>).</summary>
    public static async Task<long> CountBlockedAsync(
        AspireFixture aspire,
        PharmacyLock gate,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        await using var connection = await OpenAsync(aspire, cancellationToken);
        return await CountBlockedAsync(connection, gate, cancellationToken);
    }

    /// <summary>
    /// Whether a backend the gate blocks holds the person in the pharmacy, granted: the advisory key an assignment and a
    /// membership's end take (<see cref="HoldPersonInPharmacyAsync"/>).
    /// </summary>
    public static async Task<bool> HoldsPersonInPharmacyBehindAsync(
        AspireFixture aspire,
        PharmacyLock gate,
        Guid person,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        Ensure.That(gate).IsNotNull();
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(HoldsKeyBehindGate, connection);
        command.Parameters.AddWithValue("gate", gate.ProcessId);
        command.Parameters.AddWithValue("key", PersonInPharmacyKey(person, pharmacy));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    /// <summary>The envelope's status in Compliance's durable inbox now, or nothing when the inbox does not hold it.</summary>
    public static async Task<string?> InboxStatusAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        return await StatusAsync(connection, messageId, cancellationToken);
    }

    public static async Task<NpgsqlConnection> OpenAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("compliance-database", cancellationToken)
            ?? throw new InvalidOperationException("Compliance's database has no connection string.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>
    /// The name of the person's hold in the pharmacy (#678, docs/adr/0065), the key held as <c>hashtextextended(name, 0)</c>.
    /// It must match <c>MemberStore</c>'s.
    /// </summary>
    private static string PersonInPharmacyKey(
        Guid person,
        Guid pharmacy) => $"compliance.person-in-pharmacy:{person:D}:{pharmacy:D}";

    private static async Task<long> CountBlockedAsync(
        NpgsqlConnection connection,
        PharmacyLock gate,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(GateWaiters.BehindRowsAndKeys, connection);
        command.Parameters.AddWithValue("gate", gate.ProcessId);
        return (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    /// <summary>The envelope's status in Compliance's durable inbox, or nothing when the inbox does not hold it.</summary>
    private static async Task<string?> StatusAsync(
        NpgsqlConnection connection,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "select status from wolverine.wolverine_incoming_envelopes where id = @id",
            connection);
        command.Parameters.AddWithValue("id", messageId);
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    /// <summary>The exception's type and message of the envelope's dead letter, or nothing when there is none.</summary>
    private static async Task<DeadLetter?> DeadLetterAsync(
        NpgsqlConnection connection,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "select exception_type, exception_message from wolverine.wolverine_dead_letters where id = @id",
            connection);
        command.Parameters.AddWithValue("id", messageId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;

        return new DeadLetter(
            await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1));
    }

    private sealed record DeadLetter(
        string? Type,
        string? Message);
}
