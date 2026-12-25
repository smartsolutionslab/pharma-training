using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyInvitations;

/// <summary>Lists them only for an active member whose role may manage members (ADR 0003): anyone else is told the pharmacy does not exist, or may not.</summary>
public sealed class ListPharmacyInvitationsHandler(IPharmacyStore pharmacies)
    : IQueryHandler<ListPharmacyInvitations, Result<PagedResult<PharmacyInvitationDto>, ApiError>>
{
    public async Task<Result<PagedResult<PharmacyInvitationDto>, ApiError>> HandleAsync(
        ListPharmacyInvitations query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var found = await pharmacies.FindAsync(query.Pharmacy, cancellationToken);
        if (!found.HasValue) return PharmacyFailures.NotFound(query.Pharmacy.Value);

        var access = found.Value.Require(query.By, Capability.ManageMembers);
        if (access is ApiError error) return error;

        var page = await pharmacies.ListInvitedMembershipsAsync(
            query.Pharmacy,
            query.Page,
            query.PageSize,
            cancellationToken);
        List<PharmacyInvitationDto> items = [.. page.Items.Select(membership => membership.ToPharmacyInvitationDto())];
        return new PagedResult<PharmacyInvitationDto>(items, page.TotalCount, page.Page, page.PageSize);
    }
}
