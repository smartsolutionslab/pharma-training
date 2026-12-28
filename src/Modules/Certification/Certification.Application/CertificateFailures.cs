using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>What a caller of a certificate is told when the module refuses (#50).</summary>
public static class CertificateFailures
{
    public static ApiError NotFound(CertificateIdentifier id) => new CertificateNotFound(id);

    public static ApiError DocumentNotReady(CertificateIdentifier id) => new CertificateDocumentNotReady(id);
}
