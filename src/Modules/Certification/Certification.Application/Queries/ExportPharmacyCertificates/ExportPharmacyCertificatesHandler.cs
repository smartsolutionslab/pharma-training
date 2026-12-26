using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Exports;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.ExportPharmacyCertificates;

/// <summary>
/// Chooses the certificates a manager exports for their pharmacy (#52, docs/adr/0032), checking in this order, the first
/// that fails answering: the caller is a person (403); the caller has an active membership in the pharmacy (404); every
/// such membership's current role grants the export (403); the period is valid (400); at most
/// <see cref="CertificateExportArchive.MaxCertificates"/> certificates are chosen (400). A certificate is chosen when its
/// holder was a member of the pharmacy at the instant it was issued, start inclusive and end exclusive, its issue day in
/// Germany lies within the period, and the pharmacy still keeps it (#53, docs/adr/0034:
/// <see cref="Certificate.IsKeptByPharmaciesAt"/>, less than the pharmacy's retention period (default five years,
/// docs/adr/0039) since its issue at the time of the request, whatever the export's period). A certificate is chosen in the database, the cut-off included; at most
/// <see cref="CertificateExportArchive.MaxCertificates"/> + 1 are read, so a refusal never loads more (#367), and a
/// certificate past the cut-off never counts towards the limit. Nothing is
/// read from blob storage here: the archive reads each PDF as it is written into the response.
/// </summary>
public sealed class ExportPharmacyCertificatesHandler(
    IMembershipStore memberships,
    ICertificateStore certificates,
    IPharmacyRetentionStore retention,
    IBlobReads blobs,
    TimeProvider time)
    : IQueryHandler<ExportPharmacyCertificates, Result<CertificateExportArchive>>
{
    public async Task<Result<CertificateExportArchive>> HandleAsync(
        ExportPharmacyCertificates query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Caller == Guid.Empty) return CertificateFailures.IdentityIncomplete();

        // The empty Guid is no pharmacy; nobody is a member of it.
        if (query.PharmacyId == Guid.Empty) return ExportFailures.PharmacyNotFound(query.PharmacyId);

        var pharmacy = PharmacyId.From(query.PharmacyId);
        var access = await CertificationAccess.RequireAsync(
            memberships,
            PersonId.From(query.Caller),
            pharmacy,
            Capability.ExportCertificates,
            cancellationToken);

        // The period is judged only for a caller who may export.
        return access switch
        {
            ApiError error => error,
            Unit => ExportPeriod.Of(query.From, query.To) switch
            {
                ApiError error => error,
                ExportPeriod period => await ExportAsync(pharmacy, period, cancellationToken),
            },
        };
    }

    private async Task<Result<CertificateExportArchive>> ExportAsync(
        PharmacyId pharmacy,
        ExportPeriod period,
        CancellationToken cancellationToken)
    {
        // Retention (#53, docs/adr/0034) is applied in the query, before the limit is counted: a certificate the pharmacy
        // no longer keeps neither appears in the export nor makes it too large.
        var now = Timestamp.From(time.GetUtcNow());

        // The pharmacy's retention period (default five years), applied to every certificate as it stands now (#391).
        var keptFor = (await retention.FindAsync(pharmacy, cancellationToken))?.Period ?? RetentionPeriod.Default;
        var chosen = await certificates.IssuedInPharmacyAsync(
            pharmacy,
            period.Start,
            period.End,
            now,
            keptFor,
            CertificateExportArchive.MaxCertificates + 1,
            cancellationToken);
        if (chosen.Count > CertificateExportArchive.MaxCertificates) return ExportFailures.TooLarge();

        return new CertificateExportArchive(period, chosen, blobs);
    }
}
