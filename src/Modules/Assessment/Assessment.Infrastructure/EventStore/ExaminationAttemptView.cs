namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>An attempt of an <see cref="ExaminationView"/>: its questions in their stored order and the learner's last answer to each.</summary>
[HoldsPrimitives("A Marten document of the inline projection, stored as JSON in this shape; a blank view of a stream older than the projection holds empty Guids, which no identifier accepts. Read through ToViewedExamination.")]
public sealed class ExaminationAttemptView
{
    public Guid Id { get; set; }

    public int Number { get; set; }

    public List<Guid> QuestionIds { get; set; } = [];

    public List<ExaminationAnswerView> Answers { get; set; } = [];

    /// <summary>Whether the attempt was submitted.</summary>
    public bool Closed { get; set; }
}
