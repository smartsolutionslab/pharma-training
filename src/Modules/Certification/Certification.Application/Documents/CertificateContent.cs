using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;

/// <summary>
/// What a certificate's PDF prints, from the certificate's snapshot (#50); the renderer lays it out and formats it. The
/// issue day is the German day. It holds no pharmacy, certificate id or person id.
/// </summary>
public sealed record CertificateContent(
    HolderName HolderName,
    CourseTitle CourseTitle,
    CourseVersionNumber CourseVersionNumber,
    CalendarDate IssuedOn,
    ScorePercent Score,
    CalendarDate ValidUntil,
    VerificationLink VerificationLink,
    Timestamp IssuedAt);
