using Aspire.Hosting.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The building block's transaction-level advisory lock under a text key, waited for at most a timeout (#678, built where
/// software-fabric#928 will generate it): a second session asking for the same key waits until the first commits, or
/// gives up past its timeout with PostgreSQL's lock_not_available (55P03). Each test has two sessions of its own on
/// Compliance's database and keys of its own; a wait is observed in <c>pg_locks</c>, never by a sleep. The upgrade that
/// brings the pack's own tests deletes these.
/// </summary>
public class AdvisoryLockTests(AspireFixture aspire)
{
    private const string NeverWaited = "the second holder never waited for the first";

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    [Fact]
    public async Task A_second_holder_of_the_same_key_gives_up_past_its_timeout()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = await ContextAsync(cancellationToken);
        await using var second = await ContextAsync(cancellationToken);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(() => second.Database.HoldAdvisoryLockAsync(
            key,
            Short,
            cancellationToken));

        refused.SqlState.ShouldBe(PostgresErrorCodes.LockNotAvailable);
    }

    [Fact]
    public async Task The_lock_is_released_when_its_transaction_commits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = await ContextAsync(cancellationToken);
        await using var second = await ContextAsync(cancellationToken);
        await using (var held = await first.Database.BeginTransactionAsync(cancellationToken))
        {
            await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
            await held.CommitAsync(cancellationToken);
        }

        await using var taken = await second.Database.BeginTransactionAsync(cancellationToken);
        await second.Database.HoldAdvisoryLockAsync(key, Short, cancellationToken);
    }

    [Fact]
    public async Task A_waiting_holder_takes_the_lock_once_the_first_commits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = await ContextAsync(cancellationToken);
        await using var second = await ContextAsync(cancellationToken);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var taking = second.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await WaitUntilBlockedBehindAsync(first, cancellationToken);
        taking.IsCompleted.ShouldBeFalse("the second holder took the lock while the first held it");
        await held.CommitAsync(cancellationToken);

        await taking.WaitAsync(Long, cancellationToken);
    }

    [Fact]
    public async Task Different_keys_do_not_wait_for_each_other()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var first = await ContextAsync(cancellationToken);
        await using var second = await ContextAsync(cancellationToken);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(Key(), Long, cancellationToken);
        await using var other = await second.Database.BeginTransactionAsync(cancellationToken);

        await second.Database.HoldAdvisoryLockAsync(Key(), Short, cancellationToken);
    }

    /// <summary>A key spliced into the SQL would end the statement early; as a parameter it is one key like any other.</summary>
    [Fact]
    public async Task A_key_is_a_parameter_never_sql()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key() + "'); SELECT pg_sleep(5); --";
        await using var first = await ContextAsync(cancellationToken);
        await using var second = await ContextAsync(cancellationToken);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(() => second.Database.HoldAdvisoryLockAsync(
            key,
            Short,
            cancellationToken));

        refused.SqlState.ShouldBe(PostgresErrorCodes.LockNotAvailable);
    }

    /// <summary>
    /// The timeout bounds the hold's statement alone: the transaction's own <c>lock_timeout</c>, here one it set itself,
    /// is put back once the lock is taken.
    /// </summary>
    [Fact]
    public async Task Taking_the_lock_leaves_the_transactions_own_lock_timeout_as_it_was()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await ContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync($"SET LOCAL lock_timeout = '7s'", cancellationToken);
        var before = await LockTimeoutAsync(context, cancellationToken);
        before.ShouldBe("7s");

        await context.Database.HoldAdvisoryLockAsync(Key(), Short, cancellationToken);

        (await LockTimeoutAsync(context, cancellationToken)).ShouldBe(before);
    }

    [Fact]
    public async Task A_lock_outside_a_transaction_is_refused_since_nothing_would_release_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await ContextAsync(cancellationToken);

        await Should.ThrowAsync<InvalidOperationException>(() => context.Database.HoldAdvisoryLockAsync(
            Key(),
            Short,
            cancellationToken));
    }

    [Fact]
    public async Task A_timeout_of_zero_is_refused_since_postgresql_reads_it_as_waiting_forever()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = await ContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await Should.ThrowAsync<GuardException>(() => context.Database.HoldAdvisoryLockAsync(
            Key(),
            TimeSpan.Zero,
            cancellationToken));
    }

    private static string Key() => $"advisory-lock-tests:{Guid.CreateVersion7()}";

    private static Task<string> LockTimeoutAsync(
        LockContext context,
        CancellationToken cancellationToken) =>
        context.Database
            .SqlQuery<string>($"SELECT current_setting('lock_timeout') AS \"Value\"")
            .SingleAsync(cancellationToken);

    /// <summary>
    /// Polls until one backend waits for a lock the holder's backend holds (<see cref="GateWaiters.BehindRowsAndKeys"/>),
    /// and fails the test when none does within <see cref="Long"/>, or when more do.
    /// </summary>
    private async Task WaitUntilBlockedBehindAsync(
        LockContext holder,
        CancellationToken cancellationToken)
    {
        var gate = ((NpgsqlConnection)holder.Database.GetDbConnection()).ProcessID;
        await using var connection = await ComplianceDatabase.OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(GateWaiters.BehindRowsAndKeys, connection);
        command.Parameters.AddWithValue("gate", gate);
        var started = TimeProvider.System.GetTimestamp();
        var blocked = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        while (blocked < 1 && TimeProvider.System.GetElapsedTime(started) < Long)
        {
            await Task.Delay(PollInterval, cancellationToken);
            blocked = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }

        blocked.ShouldBe(1L, NeverWaited);
    }

    /// <summary>A session of its own on Compliance's database.</summary>
    private async Task<LockContext> ContextAsync(CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("compliance-database", cancellationToken)
            ?? throw new InvalidOperationException("Compliance's database has no connection string.");
        return new LockContext(new DbContextOptionsBuilder<LockContext>().UseNpgsql(connectionString).Options);
    }
}
