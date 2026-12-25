using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging.Tests;

/// <summary>A module's unit of work over <see cref="FlushDbContext"/>, as the modules whose commits can lose a race derive theirs.</summary>
public sealed class FlushUnitOfWork(IDbContextOutbox<FlushDbContext> outbox)
    : RaceAnsweringUnitOfWork<FlushDbContext>(
        outbox,
        Metadata(),
        [],
        NullLogger.Instance)
{
    private static IntegrationEventMetadata Metadata() => new(new FakeTimeProvider());
}
