using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>
/// What the announcement sweep (<see cref="AnnouncementSweepPass"/>) hands Assessment's sweeps, as Assessment's own
/// values: the window it reads and the marker of an event it settled, keyed on the examination's stream and the event's
/// version there.
/// </summary>
internal static class SweepMappings
{
    extension(UnannouncedEvent stored)
    {
        public AnnouncedEvent ToAnnouncedEvent(DateTimeOffset announcedAt) =>
            new()
            {
                StreamId = ExaminationIdentifier.From(stored.StreamId),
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
