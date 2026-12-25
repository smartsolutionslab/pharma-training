using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetMyPharmacy;

public sealed class GetMyPharmacyHandler(IPharmacyStore pharmacies)
    : IQueryHandler<GetMyPharmacy, Result<MyPharmacyDto>>
{
    public async Task<Result<MyPharmacyDto>> HandleAsync(
        GetMyPharmacy query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (query.Id == Guid.Empty) return PharmacyFailures.NotFound(query.Id);

        if (await pharmacies.FindAsync(PharmacyId.From(query.Id), cancellationToken) is not { } pharmacy
            || pharmacy.ActiveMembershipOf(query.Person) is not { } membership)
        {
            return PharmacyFailures.NotFound(query.Id);
        }

        return pharmacy.ToMyPharmacyDto(membership);
    }
}
