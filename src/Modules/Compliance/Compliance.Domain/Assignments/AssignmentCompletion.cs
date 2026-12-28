namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>Whether a certificate completed the assignment: <see cref="NotCompleted"/>, or <see cref="CompletedWith"/> one.</summary>
public abstract record AssignmentCompletion
{
    /// <summary>The completion from the two values it is stored as; without both there is none.</summary>
    public static AssignmentCompletion Of(
        CertificateIdentifier? certificate,
        Timestamp? completedAt) =>
        certificate is not null && completedAt is not null
            ? new CompletedWith(certificate, completedAt)
            : new NotCompleted();
}
