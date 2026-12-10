namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

public sealed record OptionNotInQuestion(
    ExaminationId Examination,
    QuestionVersionId Question,
    AnswerOptionId Option)
    : DomainError("assessment.option-not-in-question", "The option is not one of the question's options.");
