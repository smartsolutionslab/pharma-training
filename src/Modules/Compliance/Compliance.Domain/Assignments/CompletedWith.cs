namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>The certificate that completed the assignment, and the instant it was issued.</summary>
public sealed record CompletedWith(
    CertificateIdentifier Certificate,
    Timestamp At)
    : AssignmentCompletion;
