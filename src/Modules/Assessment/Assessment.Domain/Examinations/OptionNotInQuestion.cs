namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

public sealed record OptionNotInQuestion(
    ExaminationIdentifier Examination,
    QuestionVersionIdentifier Question,
    AnswerOptionIdentifier Option)
    : DomainError("assessment.option-not-in-question", "The option is not one of the question's options.");
