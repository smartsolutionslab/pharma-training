namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>
/// A stored event Assessment announced (#277, docs/adr/0016): the marker is written in the same commit as the event and
/// its announcement. No sweep of this release reads it (#732). A replica of a release before it, beside this one during a
/// rolling deploy or alone after a rollback, announces every stored ExaminationPassed and ExaminationExhausted without one
/// a second time (#307), and one of a release before #709 every AttemptSubmitted. Keyed by the
/// stream and Marten's version of the event in it, counted from 1.
/// </summary>
public sealed class AnnouncedEvent
{
    public Guid StreamId { get; set; }

    public long StreamVersion { get; set; }

    public DateTimeOffset AnnouncedAt { get; set; }
}
