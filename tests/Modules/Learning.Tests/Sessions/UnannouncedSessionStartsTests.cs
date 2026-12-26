using System.Data.Common;
using Marten;
using Marten.Exceptions;
using Npgsql;
using NSubstitute.ExceptionExtensions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// Loading a stored session start for Learning's announcement sweep of starts (#679, as #337 for completions): a database
/// failure once Marten's command runs (a dropped connection, a command timeout) reaches Marten's exception transformer,
/// which wraps the NpgsqlException in a MartenCommandException, no DbException. The finder hands the sweep the
/// DbException it wraps, so the pass ends on the outage instead of skipping the start as unreadable, and the Application
/// never sees Marten's types.
/// </summary>
public class UnannouncedSessionStartsTests
{
    [Fact]
    public async Task A_database_failure_Marten_wraps_while_a_start_is_loaded_arrives_as_the_DbException_it_wraps()
    {
        var dropped = new NpgsqlException("Exception while reading from stream", new EndOfStreamException());
        var martenCommandException = new MartenCommandException(
            new NpgsqlCommand("select data from mt_events"),
            dropped);
        var finder = new UnannouncedSessionStarts(StoreThatFailsWith(martenCommandException));

        var thrown = await Should.ThrowAsync<DbException>(() => finder.LoadAsync(
            Found(),
            TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(dropped);
    }

    private static IDocumentStore StoreThatFailsWith(Exception failure)
    {
        var session = Substitute.For<IQuerySession>();
        session.Events.LoadAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).ThrowsAsync(failure);
        var store = Substitute.For<IDocumentStore>();
        store.QuerySession().Returns(session);
        return store;
    }

    private static UnannouncedEvent Found() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 1, TimeProvider.System.GetUtcNow(), 42);
}
