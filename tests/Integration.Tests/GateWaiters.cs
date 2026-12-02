namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The queries that count the backends behind a test's gate (#561), shared by <see cref="EditorialDatabase"/> and
/// <see cref="OrganisationDatabase"/>. A backend counts only when the database ties it to something the test owns: it
/// waits for a row, transaction or advisory key the gate holds, or, behind a gate that locks a whole table, it holds the
/// test's version row or address key while it waits. The recursion ("behind a backend already counted") follows waits
/// for a row, transaction or key lock held by a counted backend, never a wait in a relation's queue, so a session of
/// another test queued on a table the test's request also uses is never pulled in. Each query reads <c>pg_locks</c> once
/// per evaluation, so the join and the recursion see one consistent lock table.
/// </summary>
internal static class GateWaiters
{
    /// <summary>
    /// The lock snapshot and its links: a backend waiting for a lock on a row, a transaction or an advisory key, and the
    /// backend holding that very lock. A wait in a relation's queue is never a link: whoever queues on a table the test's
    /// request also uses is not the test's. The first request to want a row the gate holds takes the row's
    /// <c>tuple</c> lock and waits for the gate's <c>transactionid</c>; each later one waits for that <c>tuple</c> lock;
    /// a request that wants a row an earlier waiter wrote, or a key an uncommitted insert holds, waits for that
    /// transaction; an advisory wait waits for the key's holder. Every <c>transactionid</c> lock is held by the backend
    /// of that transaction, so the holder is always a backend.
    /// </summary>
    public const string Waits =
        """
        locks AS MATERIALIZED (SELECT * FROM pg_locks),
        waits AS (
            SELECT waiting.pid AS waiter, holding.pid AS holder
            FROM locks waiting
            JOIN locks holding
              ON holding.granted AND holding.pid <> waiting.pid
             AND holding.locktype = waiting.locktype
             AND holding.database IS NOT DISTINCT FROM waiting.database
             AND holding.relation IS NOT DISTINCT FROM waiting.relation
             AND holding.page IS NOT DISTINCT FROM waiting.page
             AND holding.tuple IS NOT DISTINCT FROM waiting.tuple
             AND holding.transactionid IS NOT DISTINCT FROM waiting.transactionid
             AND holding.classid IS NOT DISTINCT FROM waiting.classid
             AND holding.objid IS NOT DISTINCT FROM waiting.objid
             AND holding.objsubid IS NOT DISTINCT FROM waiting.objsubid
            WHERE NOT waiting.granted AND waiting.locktype IN ('transactionid', 'tuple', 'advisory')
        )
        """;

    /// <summary>
    /// The backends that wait for a row, transaction or advisory key the gate's backend (<c>@gate</c>) holds, and those
    /// behind them through rows and keys: for every gate that holds rows or keys of the test.
    /// </summary>
    public const string BehindRowsAndKeys =
        $"""
        WITH RECURSIVE
        {Waits},
        behind(pid) AS (
            SELECT waits.waiter FROM waits WHERE waits.holder = @gate
            UNION
            SELECT waits.waiter FROM waits JOIN behind ON waits.holder = behind.pid
        )
        SELECT count(*) FROM behind
        """;

    /// <summary>
    /// Behind a gate (<c>@gate</c>) that locks one of Editorial's tables: the backends the gate blocks that hold the
    /// transaction whose id is the version row's <c>xmax</c> (<c>@version</c>), so have updated that row before they
    /// came to wait (#492), and those behind them through rows and keys. An uncommitted update leaves the committed row
    /// visible with the updater's id in <c>xmax</c>; comparing it with the backend's held <c>transactionid</c> locks
    /// covers an update made inside a savepoint too.
    /// </summary>
    public const string BehindVersion =
        $"""
        WITH RECURSIVE
        {Waits},
        behind(pid) AS (
            SELECT locks.pid FROM locks
            WHERE locks.granted AND locks.locktype = 'transactionid'
              AND locks.transactionid = (SELECT version.xmax FROM editorial.course_versions version WHERE version.id = @version)
              AND @gate = ANY(pg_blocking_pids(locks.pid))
            UNION
            SELECT waits.waiter FROM waits JOIN behind ON waits.holder = behind.pid
        )
        SELECT count(*) FROM behind
        """;

    /// <summary>
    /// Behind a gate (<c>@gate</c>) that locks one of Organisation's invitation tables: the backends the gate blocks that
    /// hold the erasure key of one of the test's addresses (<c>@keys</c>, each <c>organisation.erasure-address:&lt;recipient
    /// id&gt;</c>), which every invite and renewal takes before the recipient and sender rows (ADR 0036), and those behind
    /// them through rows and keys. The key is decoded from <c>pg_locks</c> as <c>pg_advisory_xact_lock(bigint)</c> stores
    /// it.
    /// </summary>
    public const string BehindAddresses =
        $"""
        WITH RECURSIVE
        {Waits},
        behind(pid) AS (
            SELECT locks.pid FROM locks
            WHERE locks.granted AND locks.locktype = 'advisory' AND locks.objsubid = 1
              AND locks.database = (SELECT oid FROM pg_database WHERE datname = current_database())
              AND ((locks.classid::bigint << 32) | locks.objid::bigint) IN (SELECT hashtextextended(name, 0) FROM unnest(@keys) AS name)
              AND @gate = ANY(pg_blocking_pids(locks.pid))
            UNION
            SELECT waits.waiter FROM waits JOIN behind ON waits.holder = behind.pid
        )
        SELECT count(*) FROM behind
        """;

    /// <summary>
    /// The backends that wait directly for a row, transaction or key the gate's backend (<c>@gate</c>) holds and hold a
    /// lock on the service's durable inbox (<c>wolverine.wolverine_incoming_envelopes</c>).
    /// </summary>
    public const string DirectWaitersHoldingIncomingEnvelopes =
        $"""
        WITH
        {Waits}
        SELECT count(DISTINCT waits.waiter) FROM waits
        JOIN locks held ON held.pid = waits.waiter AND held.granted
        WHERE waits.holder = @gate
          AND held.relation = 'wolverine.wolverine_incoming_envelopes'::regclass
        """;
}
