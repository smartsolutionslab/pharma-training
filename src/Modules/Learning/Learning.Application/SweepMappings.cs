using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>
/// What the announcement sweep's pages hand Learning's sweeps, as Learning's own values: the window they read and the
/// marker of an event they settled, keyed on the session's stream and the event's version there.
/// </summary>
internal static class SweepMappings
{
    extension(UnannouncedEvent stored)
    {
        public AnnouncedEvent ToAnnouncedEvent(DateTimeOffset announcedAt) =>
            new()
            {
                StreamId = LearningSessionIdentifier.From(stored.StreamId),
                StreamVersion = StreamVersion.From(stored.StreamVersion),
                AnnouncedAt = Timestamp.From(announcedAt),
            };
    }

    extension(DateTimeOffset instant)
    {
        public Timestamp ToTimestamp() => Timestamp.From(instant);
    }

    extension(long sequence)
    {
        public EventSequence ToEventSequence() => EventSequence.From(sequence);
    }

    extension(int limit)
    {
        public EventLimit ToEventLimit() => EventLimit.From(limit);
    }
}
