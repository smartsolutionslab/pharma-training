namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>A completion that did not occur after the exhaustion earns no new attempts (docs/adr/0012, #696).</summary>
public sealed record CompletionPredatesExhaustion(
    ExaminationIdentifier Examination,
    Timestamp CompletedAt,
    Timestamp ExhaustedAt)
    : DomainError(
        "assessment.completion-predates-exhaustion",
        "The content was completed before the examination was exhausted, so it unlocks no new attempts.");
