using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.ExportPharmacyCertificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.GetCertificateDocument;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.GetRetentionPeriod;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.ListMyCertificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;

/// <summary>The caller and what the route names, as the queries the endpoints without a body send.</summary>
internal static class CertificationCallerMappings
{
    extension(CertificationCaller caller)
    {
        public GetCertificateDocument ToGetCertificateDocument(CertificateIdentifier certificate) =>
            new(certificate, PersonIdentifier.From(caller.Person));

        public GetRetentionPeriod ToGetRetentionPeriod(PharmacyIdentifier pharmacy) =>
            new(pharmacy, PersonIdentifier.From(caller.Person));

        public ExportPharmacyCertificates ToExportPharmacyCertificates(
            PharmacyIdentifier pharmacy,
            CalendarDate? from,
            CalendarDate? to) =>
            new(pharmacy, PersonIdentifier.From(caller.Person), from, to);

        public ListMyCertificates ToListMyCertificates(
            Page page,
            PageSize pageSize) =>
            new(PersonIdentifier.From(caller.Person), page, pageSize);
    }
}
