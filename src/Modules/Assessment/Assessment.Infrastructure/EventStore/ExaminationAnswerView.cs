namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>The learner's last answer to a question of an <see cref="ExaminationAttemptView"/>.</summary>
[HoldsPrimitives("A Marten document of the inline projection, stored as JSON in this shape; a blank view of a stream older than the projection holds empty Guids, which no identifier accepts. Read through ToViewedExamination.")]
public sealed class ExaminationAnswerView
{
    public Guid QuestionId { get; set; }

    public List<Guid> OptionIds { get; set; } = [];
}
