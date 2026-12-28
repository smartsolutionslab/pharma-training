namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

public sealed record ExaminationNotUnlocked(
    ExaminationIdentifier Examination,
    ExaminationStatus Status)
    : DomainError("assessment.examination-not-unlocked", "The test is not unlocked at the moment.");
