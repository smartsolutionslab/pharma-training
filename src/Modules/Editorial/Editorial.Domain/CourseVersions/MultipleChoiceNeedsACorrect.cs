namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record MultipleChoiceNeedsACorrect(QuestionIdentifier Question)
    : DomainError("editorial.multiple-choice-a-correct", "A multiple-choice question has at least one correct answer.");
