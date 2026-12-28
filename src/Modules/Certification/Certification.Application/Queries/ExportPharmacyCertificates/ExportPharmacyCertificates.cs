using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Exports;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.ExportPharmacyCertificates;

/// <summary>A pharmacy's certificates issued from <paramref name="From"/> through <paramref name="To"/>, as a ZIP for its manager (#52).</summary>
public sealed record ExportPharmacyCertificates(
    PharmacyIdentifier PharmacyId,
    PersonIdentifier Caller,
    CalendarDate? From,
    CalendarDate? To) : IQuery<Result<CertificateExportArchive>>;
