using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>
/// A consumer that holds a person or a stream for its whole use case takes the lock in a transaction it opens on the
/// module's context, and leaves committing it to the unit of work.
/// </summary>
public sealed class EventSourcedUnitOfWorkTests(ApplicationDatabase database)
{
    [Fact]
    public async Task What_is_saved_in_a_transaction_the_use_case_opened_for_a_lock_is_committed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var copy = Guid.CreateVersion7();
        await using var other = Context();
        await other.Database.ExecuteSqlAsync(
            $"CREATE TABLE IF NOT EXISTS held_copies (id uuid PRIMARY KEY)",
            cancellationToken);
        // The unit of work commits a transaction with Wolverine's outbox, also without an event, and that asks the runtime
        // for its message database.
        using var host = Messaging();
        await using (var context = Context())
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
            await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(676)", cancellationToken);
            await context.Database.ExecuteSqlAsync($"INSERT INTO held_copies VALUES ({copy})", cancellationToken);

            var unitOfWork = new EventSourcedUnitOfWork(
                context,
                Substitute.For<IAggregateStore, IMartenAggregateStore>(),
                host.Services.GetRequiredService<IWolverineRuntime>());
            await unitOfWork.CommitAsync(cancellationToken);
        }

        var stored = await other.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM held_copies WHERE id = {copy}").SingleAsync(cancellationToken);
        stored.ShouldBe(1);
    }

    private IHost Messaging()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddWolverine(options =>
        {
            options.Discovery.DisableConventionalDiscovery();
            options.PersistModuleMessages(database.ConnectionString);
            options.UseEntityFrameworkCoreTransactions();
        });
        return builder.Build();
    }

    private LockContext Context() =>
        new(new DbContextOptionsBuilder<LockContext>().UseNpgsql(database.ConnectionString).Options);
}
