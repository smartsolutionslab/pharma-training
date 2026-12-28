namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record QuestionNotApproved(
    CourseVersionIdentifier Version,
    QuestionIdentifier Question)
    : DomainError("editorial.question-not-approved", "Every question must be approved before publishing.");
