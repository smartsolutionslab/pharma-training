namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

public sealed record DefinitionOfAnotherVersion(
    ExaminationIdentifier Examination,
    CourseVersionIdentifier CourseVersion)
    : DomainError(
        "assessment.definition-of-another-version",
        "The test definition does not belong to this course version.");
