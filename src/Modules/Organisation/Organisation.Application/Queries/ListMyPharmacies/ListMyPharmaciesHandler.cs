using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListMyPharmacies;

public sealed class ListMyPharmaciesHandler(IPharmacyStore pharmacies)
    : IQueryHandler<ListMyPharmacies, Result<PagedResult<MyPharmacyDto>>>
{
    public async Task<Result<PagedResult<MyPharmacyDto>>> HandleAsync(
        ListMyPharmacies query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var page = await pharmacies.ListWithActiveMemberAsync(
            query.Person,
            query.Page,
            query.PageSize,
            cancellationToken);
        List<MyPharmacyDto> items = [];
        foreach (var pharmacy in page.Items)
        {
            if (pharmacy.ActiveMembershipOf(query.Person) is { } membership)
            {
                items.Add(pharmacy.ToMyPharmacyDto(membership));
            }
        }

        return new PagedResult<MyPharmacyDto>(items, page.TotalCount, page.Page, page.PageSize);
    }
}
