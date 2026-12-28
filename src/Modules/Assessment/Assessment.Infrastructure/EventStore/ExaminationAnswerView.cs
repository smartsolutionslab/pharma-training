namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>The learner's last answer to a question of an <see cref="ExaminationAttemptView"/>.</summary>
[HoldsPrimitives("Part of the ExaminationView document the inline projection stores as JSON, in this shape. Read through ToViewedExamination.")]
public sealed class ExaminationAnswerView
{
    public Guid QuestionId { get; set; }

    public List<Guid> OptionIds { get; set; } = [];
}
