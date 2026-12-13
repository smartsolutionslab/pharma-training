namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

public sealed record SingleChoiceTakesOneOption(
    ExaminationId Examination,
    QuestionVersionId Question)
    : DomainError(
        "assessment.single-choice-takes-one-option",
        "The question is single choice: choose exactly one option.");
