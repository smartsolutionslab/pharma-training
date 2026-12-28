using System.Data;
using Marten;
using Microsoft.Extensions.Logging.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore.Tests;

/// <summary>
/// Aggregate events commit in the event store's transaction and the DbContext's rows after them, in one of their own. What
/// also publishes is refused (LearningErasureCommitTests, on PostgreSQL).
/// </summary>
public class MixedCommitTests
{
    private readonly IDocumentSession session = Substitute.For<IDocumentSession>();

    /// <summary>The order docs/adr/0012 decided for Assessment's handled markers: the events, then the rows.</summary>
    [Fact]
    public async Task A_commit_of_aggregate_events_and_rows_that_publishes_nothing_stores_the_events()
    {
        var store = await StoreWithStagedEventsAsync();
        await using var context = new TestDbContext();
        context.Add(new TestRow { Id = Guid.CreateVersion7() });

        var unitOfWork = new TestUnitOfWork(context, store, new FakeLogger<TestUnitOfWork>());
        await unitOfWork.CommitAsync(TestContext.Current.CancellationToken);

        await session.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        store.HasStagedEvents.ShouldBeFalse();
    }

    private async Task<TestAggregateStore> StoreWithStagedEventsAsync()
    {
        var documents = Substitute.For<IDocumentStore>();
        documents.LightweightSession(Arg.Any<IsolationLevel>()).Returns(session);
        var store = new TestAggregateStore(documents);
        store.StageIn(new MartenStagedEvents());
        var aggregate = Substitute.For<IEventSourced>();
        var id = Substitute.For<IAggregateIdentifier>();
        id.Value.Returns(Guid.CreateVersion7());
        aggregate.Id.Returns(id);
        aggregate.PendingEvents.Returns([Substitute.For<IDomainEvent>()]);
        await store.SaveAsync(aggregate, TestContext.Current.CancellationToken);
        return store;
    }
}
