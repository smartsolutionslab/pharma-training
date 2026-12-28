using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>What Certification reads from <see cref="CertificateDocumentRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CertificateDocumentRequestedV1Mappings
{
    extension(CertificateDocumentRequestedV1 message)
    {
        public CertificateIdentifier ToCertificateIdentifier() => CertificateIdentifier.From(message.CertificateId);
    }
}
