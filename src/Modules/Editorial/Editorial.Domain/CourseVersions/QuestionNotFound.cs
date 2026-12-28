namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record QuestionNotFound(
    CourseVersionIdentifier Version,
    QuestionIdentifier Question)
    : DomainError("editorial.question-not-found", "The course version has no such question.");
