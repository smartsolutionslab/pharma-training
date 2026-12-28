namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record TooFewAnswers(QuestionIdentifier Question)
    : DomainError("editorial.too-few-options", "A question needs at least two answer options.");
