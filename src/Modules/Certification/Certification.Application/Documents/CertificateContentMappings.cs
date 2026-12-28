using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;

/// <summary>What a certificate's PDF prints, taken from the certificate's snapshot alone; pure, no I/O.</summary>
public static class CertificateContentMappings
{
    extension(Certificate certificate)
    {
        public CertificateContent ToCertificateContent(Uri verificationLink)
        {
            Ensure.That(certificate).IsNotNull();

            return new CertificateContent(
                certificate.HolderName,
                certificate.CourseTitle,
                certificate.CourseVersionNumber,
                certificate.IssuedAt.DayInGermany(),
                certificate.Score,
                certificate.ValidUntil,
                VerificationLink.From(verificationLink),
                certificate.IssuedAt);
        }
    }
}
