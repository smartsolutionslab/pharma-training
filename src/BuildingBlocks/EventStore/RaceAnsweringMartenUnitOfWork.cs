using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using JasperFx.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Wolverine.Runtime;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// The unit of work of an event-sourced module whose commit can lose a race the use case expects (docs/adr/0016): the
/// generated <see cref="MartenUnitOfWork{TContext}"/>, which commits the staged events, the integration events and the
/// markers of the announced events in one transaction, with <see cref="TryCommitAsync"/> beside it.
/// </summary>
public abstract partial class RaceAnsweringMartenUnitOfWork<TContext>(
    TContext context,
    IAggregateStore aggregates,
    IntegrationEventMetadata metadata,
    IWolverineRuntime runtime,
    ILogger logger)
    : MartenUnitOfWork<TContext>(
        context,
        aggregates,
        metadata,
        runtime)
    where TContext : DbContext
{
    /// <summary>
    /// <see cref="MartenUnitOfWork{TContext}.CommitAsync"/> for a commit that can lose a race, answering how it lost
    /// (<see cref="LostRace"/>), having stored and sent nothing: <see cref="VersionMovedOn"/> when another append landed on
    /// a stream since its aggregate was loaded (Marten's expected-version check refuses it with
    /// <see cref="EventStreamUnexpectedMaxEventIdException"/>), and <see cref="SaveDeadlocked"/> for a deadlock (40P01) or
    /// serialization failure (40001). A stream created twice (<see cref="ExistingStreamIdCollisionException"/>) is neither:
    /// it stays the host's 409 already-exists (docs/adr/0010). Beside staged events, what the module's DbContext saves comes
    /// after their transaction, so its failure (<see cref="DbUpdateException"/>) never answers as a race that stored nothing.
    /// </summary>
    public async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CommitAsync(cancellationToken);
            return Success(Unit.Value);
        }
        catch (Exception exception) when (exception is not DbUpdateException && Deadlocked(exception) is { } ended)
        {
            LogDeadlocked(logger, ended, ended.SqlState, GetType().Name);
            return Failure(LostRaces.Deadlocked(ended.SqlState));
        }
        catch (Exception exception) when (MovedOn(exception))
        {
            return Failure(LostRaces.VersionMovedOn());
        }
    }

    /// <summary>
    /// The deadlock or serialization failure that ended the commit, wherever it is wrapped (every inner exception of an
    /// <see cref="AggregateException"/> included); it wins over another append that landed beside it, as in the EF modules.
    /// </summary>
    private static PostgresException? Deadlocked(Exception exception) => exception switch
    {
        PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure } ended => ended,
        AggregateException aggregate => aggregate.InnerExceptions.Select(Deadlocked).FirstOrDefault(ended => ended is not null),
        { InnerException: { } inner } => Deadlocked(inner),
        _ => null,
    };

    /// <summary>Whether Marten's expected-version check refused an append: another one landed on the stream since it was loaded.</summary>
    private static bool MovedOn(Exception exception) => exception switch
    {
        EventStreamUnexpectedMaxEventIdException => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(MovedOn),
        { InnerException: { } inner } => MovedOn(inner),
        _ => false,
    };

    // As the EF modules' unit of work logs it (#162): a deadlock that keeps happening shows in the telemetry, not only as
    // 409s, with the PostgresException attached (its Detail redacted, docs/adr 0002); a stream that moved on is ordinary.
    [LoggerMessage(Level = LogLevel.Warning, Message = "PostgreSQL ended a commit of {UnitOfWork}'s event store with SqlState {SqlState}; answered as a lost race.")]
    private static partial void LogDeadlocked(
        ILogger logger,
        Exception exception,
        string sqlState,
        string unitOfWork);
}
