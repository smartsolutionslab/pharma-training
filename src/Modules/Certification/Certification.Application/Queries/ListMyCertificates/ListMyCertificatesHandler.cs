using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.ListMyCertificates;

/// <summary>
/// Lists a page of the caller's own certificates, newest first, each valid or expired on today's German day (#295).
/// Only the caller's are counted and listed, whether or not the membership they were earned in still runs. The store
/// pages the certificates and they are mapped here, since the validity depends on today.
/// </summary>
public sealed class ListMyCertificatesHandler(
    ICertificateStore certificates,
    TimeProvider time)
    : IQueryHandler<ListMyCertificates, Result<PagedResult<HeldCertificateDto>>>
{
    public async Task<Result<PagedResult<HeldCertificateDto>>> HandleAsync(
        ListMyCertificates query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var (caller, page, pageSize) = query;
        var listed = await certificates.ListForHolderAsync(caller, page, pageSize, cancellationToken);
        var today = Timestamp.From(time.GetUtcNow()).DayInGermany();
        return new PagedResult<HeldCertificateDto>(
            [.. listed.Items.Select(certificate => certificate.ToHeldCertificateDto(today))],
            listed.TotalCount,
            listed.Page,
            listed.PageSize);
    }
}
