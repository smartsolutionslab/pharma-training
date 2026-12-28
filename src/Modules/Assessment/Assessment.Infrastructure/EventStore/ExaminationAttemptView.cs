namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>An attempt of an <see cref="ExaminationView"/>: its questions in their stored order and the learner's last answer to each.</summary>
[HoldsPrimitives("Part of the ExaminationView document the inline projection stores as JSON, in this shape. Read through ToViewedExamination.")]
public sealed class ExaminationAttemptView
{
    public Guid Id { get; set; }

    public int Number { get; set; }

    public List<Guid> QuestionIds { get; set; } = [];

    public List<ExaminationAnswerView> Answers { get; set; } = [];

    /// <summary>Whether the attempt was submitted.</summary>
    public bool Closed { get; set; }
}
