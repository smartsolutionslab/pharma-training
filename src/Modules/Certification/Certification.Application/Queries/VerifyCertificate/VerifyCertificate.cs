using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.VerifyCertificate;

/// <summary>The certificate a QR code's <paramref name="Code"/> names, as anyone may see it; null for a malformed one.</summary>
public sealed record VerifyCertificate(VerificationCode? Code) : IQuery<Result<CertificateVerificationDto>>;
