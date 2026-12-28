namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>
/// An examination as its events leave it, kept by an inline projection of its stream in the same transaction as the
/// stream (ADR 0064): what the start answers from. A stream older than the projection has no view, or a blank one
/// (<see cref="Opened"/> false) once a later event reached it; a read then replays the stream instead.
/// </summary>
[HoldsPrimitives("A Marten document of the inline projection, stored as JSON in this shape; a blank view of a stream older than the projection holds empty Guids, which no identifier accepts. Read through ToViewedExamination.")]
public sealed class ExaminationView
{
    public Guid Id { get; set; }

    /// <summary>Whether the view saw the examination open; false for a stream that existed before the projection.</summary>
    public bool Opened { get; set; }

    public Guid SessionId { get; set; }

    public Guid LearnerId { get; set; }

    public Guid CourseVersionId { get; set; }

    /// <summary>Every attempt the view saw start, oldest first.</summary>
    public List<ExaminationAttemptView> Attempts { get; set; } = [];
}
