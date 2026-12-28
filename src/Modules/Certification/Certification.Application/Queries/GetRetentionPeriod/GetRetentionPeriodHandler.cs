using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.GetRetentionPeriod;

/// <summary>
/// The pharmacy's retention period (#391, docs/adr/0039), checking in this order, the first that fails answering: the
/// caller has an active membership in the pharmacy (404); every such membership's current role grants
/// <see cref="Capability.ManageRetention"/> (403). A pharmacy that chose none keeps the default of five years.
/// </summary>
public sealed class GetRetentionPeriodHandler(
    IMembershipStore memberships,
    IPharmacyRetentionStore retention)
    : IQueryHandler<GetRetentionPeriod, Result<CertificationRetentionPeriodDto>>
{
    public async Task<Result<CertificationRetentionPeriodDto>> HandleAsync(
        GetRetentionPeriod query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var (pharmacy, caller) = query;
        var access = await CertificationAccess.RequireAsync(
            memberships,
            caller,
            pharmacy,
            Capability.ManageRetention,
            cancellationToken);
        return access switch
        {
            ApiError error => error,
            Unit => (await retention.FindAsync(pharmacy, cancellationToken)).ToCertificationRetentionPeriodDto(),
        };
    }
}
