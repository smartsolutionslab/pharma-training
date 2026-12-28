using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

public sealed record CertificateDocumentNotReady(CertificateIdentifier Id)
    : ApiError(
        "certification.document-not-ready",
        "The certificate's PDF is being created; ask again shortly.",
        HttpStatusCode.Conflict);
