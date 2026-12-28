using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// The stored <c>SessionStarted</c> events without a committed marker (#679), as the event store would find them in the
/// streams of the in-memory store: in the order the store appended them, at most as many as asked for, each at its place
/// in <see cref="InMemoryLearningSessions.Appended"/> as its sequence, counted from 1, and a page holds only those after
/// the sequence it was asked to read after. A marker counts once a commit of the unit of work kept it
/// (<see cref="InMemoryAnnouncedEvents.Committed"/>): a start whose commit failed is found, one whose commit happened is
/// not. Like <see cref="InMemoryUnannouncedContentCompletions"/>, it does not apply the window, and every question is
/// recorded, so a test sees the window and the limit a pass asked for. The start of a stream in <see cref="Unreadable"/>
/// is found but throws when it is loaded, as an event Marten can no longer read would.
/// </summary>
internal sealed class InMemoryUnannouncedSessionStarts(
    InMemoryLearningSessions sessions,
    InMemoryAnnouncedEvents announced) : IUnannouncedSessionStarts
{
    private readonly Dictionary<Guid, AppendedEvent> loaded = [];

    public List<Question> Asked { get; } = [];

    /// <summary>The streams whose start is found but cannot be read.</summary>
    public HashSet<Guid> Unreadable { get; } = [];

    /// <summary>The streams whose start is found, but the database is gone when it is loaded.</summary>
    public HashSet<Guid> Unreachable { get; } = [];

    public Task<IReadOnlyList<UnannouncedEvent>> FindAsync(
        Timestamp storedFrom,
        Timestamp storedUntil,
        EventSequence after,
        EventLimit limit,
        CancellationToken cancellationToken)
    {
        Asked.Add(new Question(storedFrom.Value, storedUntil.Value, after.Value, limit.Value));
        IReadOnlyList<UnannouncedEvent> found = [.. sessions.Appended
            .Select((appended, index) => (Appended: appended, Sequence: index + 1L))
            .Where(stored => stored.Appended.Event is SessionStarted && stored.Sequence > after.Value && !IsAnnounced(stored.Appended))
            .Take(limit.Value)
            .Select(stored => Found(stored.Appended, stored.Sequence))];
        return Task.FromResult(found);
    }

    public Task<SessionStarted> LoadAsync(
        UnannouncedEvent found,
        CancellationToken cancellationToken)
    {
        var stored = loaded[found.EventId];
        if (Unreachable.Contains(stored.Stream)) throw new DatabaseUnavailable();

        if (Unreadable.Contains(stored.Stream))
        {
            throw new JsonException("The stored event does not match SessionStarted.");
        }

        return Task.FromResult((SessionStarted)stored.Event);
    }

    private bool IsAnnounced(AppendedEvent appended) =>
        announced.Committed.Any(marker => marker.StreamId.Value == appended.Stream && marker.StreamVersion.Value == appended.StreamVersion);

    /// <summary>The found event, stored when the session started, as the event store's timestamp has it.</summary>
    private UnannouncedEvent Found(
        AppendedEvent appended,
        long sequence)
    {
        var id = Guid.CreateVersion7();
        loaded[id] = appended;
        return new UnannouncedEvent(
            id,
            appended.Stream,
            appended.StreamVersion,
            ((SessionStarted)appended.Event).StartedAt.Value,
            sequence);
    }

    public sealed record Question(
        DateTimeOffset StoredFrom,
        DateTimeOffset StoredUntil,
        long After,
        int Limit);
}
