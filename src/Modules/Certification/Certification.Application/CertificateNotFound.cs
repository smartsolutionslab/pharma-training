using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>No certificate of the caller has the id: an unknown id and someone else's certificate answer alike.</summary>
public sealed record CertificateNotFound(CertificateIdentifier Id)
    : ApiError("certification.certificate-not-found", "You hold no certificate with this id.", HttpStatusCode.NotFound);
