using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.IntegrationEvents;

/// <summary>How the module's domain events are announced to other modules; pure, no I/O.</summary>
public static class CertificationIntegrationEventMappings
{
    extension(CertificateIssued issued)
    {
        public CertificateIssuedV1 ToIntegrationEvent()
        {
            Ensure.That(issued).IsNotNull();

            return new CertificateIssuedV1(
                issued.Certificate.Value,
                issued.Holder.Value,
                issued.Course.Value,
                issued.CourseVersion.Value,
                issued.IssuedAt.Value,
                issued.ValidUntil.Value);
        }

        /// <summary>The request for the issued certificate's PDF, which stays on Certification's host (#50).</summary>
        public CertificateDocumentRequestedV1 ToDocumentRequest()
        {
            Ensure.That(issued).IsNotNull();

            return new CertificateDocumentRequestedV1(issued.Certificate.Value);
        }
    }
}
