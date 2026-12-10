namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>The learner's last answer to a question of an <see cref="ExaminationAttemptView"/>.</summary>
public sealed class ExaminationAnswerView
{
    public Guid QuestionId { get; set; }

    public List<Guid> OptionIds { get; set; } = [];
}
