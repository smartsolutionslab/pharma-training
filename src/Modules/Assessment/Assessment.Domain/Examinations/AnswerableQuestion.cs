namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>
/// A question of the version as an answer may choose from it, from Assessment's copy of the test definition: its options
/// and how many may be chosen, never its solution. Handed to <see cref="Examination.Answer"/> by the Application, since
/// the aggregate does not keep the definition (#696).
/// </summary>
public sealed record AnswerableQuestion(
    QuestionVersionIdentifier Question,
    QuestionChoice Choice,
    IReadOnlyList<AnswerOptionIdentifier> Options);
