using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>
/// The stored SessionStarted events that have no marker in <c>announced_events</c> (#679): their announcement never
/// left. Implemented in the module's Infrastructure project over its event store.
/// </summary>
public interface IUnannouncedSessionStarts
{
    /// <summary>
    /// Those stored from <paramref name="storedFrom"/> to <paramref name="storedUntil"/> and after <paramref name="after"/>
    /// in the event store's sequence (<see cref="UnannouncedEvent.Sequence"/>), oldest first, at most
    /// <paramref name="limit"/>; their data is not read.
    /// </summary>
    Task<IReadOnlyList<UnannouncedEvent>> FindAsync(
        Timestamp storedFrom,
        Timestamp storedUntil,
        EventSequence after,
        EventLimit limit,
        CancellationToken cancellationToken);

    /// <summary>The stored session start <paramref name="found"/> names, as Marten stored it; throws when it cannot be read.</summary>
    Task<SessionStarted> LoadAsync(
        UnannouncedEvent found,
        CancellationToken cancellationToken);
}
