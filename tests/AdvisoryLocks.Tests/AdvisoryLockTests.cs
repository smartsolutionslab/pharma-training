using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>
/// A transaction-level advisory lock under a text key, waited for at most a timeout: a second session asking for the
/// same key waits until the first commits, or gives up past its timeout with PostgreSQL's lock_not_available (55P03).
/// </summary>
public sealed class AdvisoryLockTests(ApplicationDatabase database)
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_second_holder_of_the_same_key_gives_up_past_its_timeout()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = Context();
        await using var second = Context();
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
        await using var first = Context();
        await using var second = Context();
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
        await using var first = Context();
        await using var second = Context();
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var taking = second.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await Task.Delay(Short, cancellationToken);
        taking.IsCompleted.ShouldBeFalse();
        await held.CommitAsync(cancellationToken);

        await taking.WaitAsync(Long, cancellationToken);
    }

    [Fact]
    public async Task A_wait_longer_than_the_command_timeout_takes_the_lock_once_the_first_commits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = Context();
        await using var second = Context();
        second.Database.SetCommandTimeout(1);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var taking = second.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        taking.IsCompleted.ShouldBeFalse();
        await held.CommitAsync(cancellationToken);

        await taking.WaitAsync(Long, cancellationToken);
        second.Database.GetCommandTimeout().ShouldBe(1);
    }

    [Fact]
    public async Task A_wait_past_its_timeout_beyond_the_command_timeout_gives_up_with_lock_not_available()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key();
        await using var first = Context();
        await using var second = Context();
        second.Database.SetCommandTimeout(1);
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(key, Long, cancellationToken);
        await using var waiting = await second.Database.BeginTransactionAsync(cancellationToken);

        var refused = await Should.ThrowAsync<PostgresException>(() => second.Database.HoldAdvisoryLockAsync(
            key,
            TimeSpan.FromSeconds(2),
            cancellationToken));

        refused.SqlState.ShouldBe(PostgresErrorCodes.LockNotAvailable);
        second.Database.GetCommandTimeout().ShouldBe(1);
    }

    [Fact]
    public async Task Different_keys_do_not_wait_for_each_other()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var first = Context();
        await using var second = Context();
        await using var held = await first.Database.BeginTransactionAsync(cancellationToken);
        await first.Database.HoldAdvisoryLockAsync(Key(), Long, cancellationToken);
        await using var other = await second.Database.BeginTransactionAsync(cancellationToken);

        await second.Database.HoldAdvisoryLockAsync(Key(), Short, cancellationToken);
    }

    [Fact]
    public async Task A_key_is_a_parameter_never_sql()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = Key() + "'); SELECT pg_sleep(5); --";
        await using var first = Context();
        await using var second = Context();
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
    public async Task Taking_the_lock_leaves_the_transactions_own_lock_timeout_as_it_was()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = Context();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var before = await LockTimeoutAsync(context, cancellationToken);

        await context.Database.HoldAdvisoryLockAsync(Key(), Short, cancellationToken);

        (await LockTimeoutAsync(context, cancellationToken)).ShouldBe(before);
    }

    [Fact]
    public async Task A_lock_outside_a_transaction_is_refused_since_nothing_would_release_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = Context();

        await Should.ThrowAsync<InvalidOperationException>(() => context.Database.HoldAdvisoryLockAsync(
            Key(),
            Short,
            cancellationToken));
    }

    [Fact]
    public async Task A_timeout_of_zero_is_refused_since_postgresql_reads_it_as_waiting_forever()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = Context();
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
        context.Database.SqlQuery<string>($"SELECT current_setting('lock_timeout') AS \"Value\"").SingleAsync(cancellationToken);

    private LockContext Context() =>
        new(new DbContextOptionsBuilder<LockContext>().UseNpgsql(database.ConnectionString).Options);
}
