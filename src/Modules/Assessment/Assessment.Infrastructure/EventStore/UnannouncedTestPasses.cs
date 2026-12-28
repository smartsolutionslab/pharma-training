using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using Marten;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>
/// The stored ExaminationPassed events without a marker (#277): one anti-join of Marten's events against
/// <c>announced_events</c>, both in the module's schema of its database, oldest first (<see cref="UnannouncedEvents"/>);
/// each found event is then loaded on its own through Marten, so its data is read as Marten stored it. It takes the store
/// alone, so the module's event store registers it once.
/// </summary>
public sealed class UnannouncedTestPasses(IDocumentStore store) : IUnannouncedTestPasses
{
    /// <summary>The module's event store and its tables live in this schema.</summary>
    public const string Schema = AssessmentAggregateStore.Schema;

    /// <summary>Marten's stored name of <see cref="ExaminationPassed"/>.</summary>
    public const string SweptEventType = "examination_passed";

    public Task<IReadOnlyList<UnannouncedEvent>> FindAsync(
        Timestamp storedFrom,
        Timestamp storedUntil,
        EventSequence after,
        EventLimit limit,
        CancellationToken cancellationToken) =>
        UnannouncedEvents.FindAsync(
            store,
            Schema,
            SweptEventType,
            storedFrom.Value,
            storedUntil.Value,
            after.Value,
            limit.Value,
            cancellationToken);

    /// <summary>
    /// A database failure Marten wraps once its command runs arrives as the <see cref="System.Data.Common.DbException"/>
    /// it wraps (<see cref="MartenDatabaseFailures"/>, #337), so the sweep ends the pass on it instead of skipping the
    /// event as unreadable.
    /// </summary>
    public Task<ExaminationPassed> LoadAsync(
        UnannouncedEvent found,
        CancellationToken cancellationToken)
    {
        Ensure.That(found).IsNotNull();

        return MartenDatabaseFailures.ReadAsync(async () =>
        {
            await using var session = store.QuerySession();
            var stored = await session.Events.LoadAsync(found.EventId, cancellationToken)
                ?? throw new InvalidOperationException($"Assessment's event store lost event {found.EventId} between finding and loading it.");
            return (ExaminationPassed)stored.Data;
        });
    }
}
