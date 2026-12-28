using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>
/// A stored event Assessment announced (#277, docs/adr/0016): the marker is written in the same outbox commit as the
/// announcement, so it exists exactly when the announcement left. The sweeps announce every stored ExaminationPassed
/// and ExaminationExhausted without one (#307); a submit marks its AttemptSubmitted too, which only the sweep of failures
/// of a release before #709 reads. Keyed by the stream and Marten's version of the event in it, counted from 1.
/// </summary>
public sealed class AnnouncedEvent
{
    public required ExaminationIdentifier StreamId { get; set; }

    public required StreamVersion StreamVersion { get; set; }

    public required Timestamp AnnouncedAt { get; set; }
}
