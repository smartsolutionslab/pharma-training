using System.Data;
using JasperFx.Events;
using Marten;
using Marten.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>
/// <see cref="RaceAnsweringMartenUnitOfWork{TContext}.TryCommitAsync"/>, without a database: Marten's session ends the
/// save as Marten 10.4 ends it, a 40001 in a <see cref="ConcurrentUpdateException"/>, a 40P01 (after Marten's own
/// retries) in a <see cref="MartenCommandException"/>, and another append in the expected-version check's exception.
/// Another append on the stream since it was loaded is a race lost to a version that moved on (the module's changed
/// code, load again); a deadlock or serialization failure, the events and the inline projections being written in one
/// transaction, is a race lost to a deadlock (concurrent-save, try again). Anything else still throws.
/// </summary>
public class StreamLostRaceTests
{
    private const string Deadlock = "a deadlock";

    private const string VersionChange = "a version that moved on";

    [Fact]
    public async Task An_append_after_another_landed_on_the_stream_is_lost_to_a_version_that_moved_on()
    {
        var store = StoreFailingWith(new EventStreamUnexpectedMaxEventIdException("The stream moved on."));

        ShouldHaveLostTo(VersionChange, await CommitAsync(store));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.DeadlockDetected)]
    [InlineData(PostgresErrorCodes.SerializationFailure)]
    public async Task A_save_postgresql_ended_as_a_deadlock_is_lost_to_a_deadlock(string sqlState)
    {
        var store = StoreFailingWith(AsMartenThrows(Ended(sqlState)));

        ShouldHaveLostTo(Deadlock, await CommitAsync(store));
    }

    [Fact]
    public async Task A_deadlock_beside_another_append_is_lost_to_the_deadlock()
    {
        var aggregateException = new AggregateException(
            new EventStreamUnexpectedMaxEventIdException("The stream moved on."),
            AsMartenThrows(Ended(PostgresErrorCodes.DeadlockDetected)));
        var store = StoreFailingWith(aggregateException);

        ShouldHaveLostTo(Deadlock, await CommitAsync(store));
    }

    /// <summary>
    /// A deadlock is logged as a warning naming its SqlState, with the PostgresException attached, as the EF modules log
    /// it, so one that keeps happening shows in the telemetry; a stream that moved on is ordinary and logs nothing.
    /// </summary>
    [Fact]
    public async Task A_deadlock_is_logged_as_a_warning_naming_its_sql_state_and_a_stream_that_moved_on_is_not()
    {
        var ended = Ended(PostgresErrorCodes.DeadlockDetected);

        await CommitAsync(StoreFailingWith(AsMartenThrows(ended)));
        await CommitAsync(StoreFailingWith(new EventStreamUnexpectedMaxEventIdException("The stream moved on.")));

        var record = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Warning);
        record.Message.ShouldContain("40P01");
        record.Exception.ShouldBeSameAs(ended);
    }

    [Fact]
    public async Task Any_other_database_error_still_throws()
    {
        var store = StoreFailingWith(Ended(PostgresErrorCodes.UniqueViolation));

        var thrown = await Should.ThrowAsync<PostgresException>(() => CommitAsync(store));
        thrown.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    /// <summary>
    /// The module's own rows are saved after the events' transaction committed, so a deadlock there is no lost race: the
    /// events are stored, and answering "nothing was stored, try again" would be wrong.
    /// </summary>
    [Fact]
    public async Task A_deadlock_after_the_events_were_stored_still_throws()
    {
        var failure = new DbUpdateException(
            "An error occurred while saving the entity changes.",
            Ended(PostgresErrorCodes.DeadlockDetected));

        var thrown = await Should.ThrowAsync<DbUpdateException>(() => CommitAsync(
            StoreFailingWith(failure: null),
            failure));

        thrown.ShouldBeSameAs(failure);
        logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_commit_that_loses_no_race_stores_the_events_once_and_answers_success()
    {
        var store = StoreFailingWith(failure: null);

        ((await CommitAsync(store)) is Unit).ShouldBeTrue();

        store.HasStagedEvents.ShouldBeFalse("a second commit would store the events again");
    }

    /// <summary>Fails unless the save lost a race, and lost it to <paramref name="expected"/>.</summary>
    private static void ShouldHaveLostTo(
        string expected,
        Result<Unit, LostRace> saved)
    {
        if (saved is not LostRace race) throw new ShouldAssertException("the save answered as stored");

        var lostTo = race switch
        {
            SaveDeadlocked => Deadlock,
            VersionMovedOn => VersionChange,
        };
        lostTo.ShouldBe(expected);
    }

    /// <summary>The exception Marten 10.4 throws around a PostgreSQL failure that ended a save: 40001 and 40P01 apart.</summary>
    private static Exception AsMartenThrows(PostgresException ended) => ended.SqlState == PostgresErrorCodes.SerializationFailure
        ? new ConcurrentUpdateException(ended)
        : new MartenCommandException(new NpgsqlCommand("insert into mt_events"), ended);

    private static PostgresException Ended(string sqlState) =>
        new($"the transaction was ended ({sqlState})", "ERROR", "ERROR", sqlState);

    /// <summary>An aggregate loaded at version 1 with one event pending, so the save appends to its stream.</summary>
    private static IEventSourced Loaded()
    {
        var aggregate = Substitute.For<IEventSourced>();
        var id = Substitute.For<IAggregateIdentifier>();
        id.Value.Returns(Guid.CreateVersion7());
        aggregate.Id.Returns(id);
        aggregate.Version.Returns(1L);
        aggregate.PendingEvents.Returns([Substitute.For<IDomainEvent>()]);
        return aggregate;
    }

    private readonly FakeLogger<TestUnitOfWork> logger = new();

    /// <summary>Stages an append to a loaded stream and commits it, as a use case does.</summary>
    private async Task<Result<Unit, LostRace>> CommitAsync(
        TestAggregateStore store,
        Exception? contextFailure = null)
    {
        await using var context = new TestDbContext(contextFailure);
        await store.SaveAsync(Loaded(), TestContext.Current.CancellationToken);
        return await new TestUnitOfWork(context, store, logger).TryCommitAsync(TestContext.Current.CancellationToken);
    }

    private static TestAggregateStore StoreFailingWith(Exception? failure)
    {
        var session = Substitute.For<IDocumentSession>();
        session.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(failure is null ? Task.CompletedTask : Task.FromException(failure));
        var documents = Substitute.For<IDocumentStore>();
        documents.LightweightSession(Arg.Any<IsolationLevel>()).Returns(session);
        var store = new TestAggregateStore(documents);
        store.StageIn(new MartenStagedEvents());
        return store;
    }
}
