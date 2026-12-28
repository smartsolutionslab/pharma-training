using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>The pharmacies and their memberships. The module's unit of work saves what is added.</summary>
public sealed class PharmacyStore(OrganisationDbContext context) : IPharmacyStore
{
    public void Add(Pharmacy pharmacy) => context.Add(pharmacy);

    public Task<Pharmacy?> FindAsync(
        PharmacyIdentifier id,
        CancellationToken cancellationToken) =>
        WithMemberships().SingleOrDefaultAsync(pharmacy => pharmacy.Id == id, cancellationToken);

    public Task<Pharmacy?> FindWithoutOtherMembersAsync(
        PharmacyIdentifier id,
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        Ensure.That(person).IsNotNull();

        return context.Set<Pharmacy>()
            .AsNoTracking()
            .Include(pharmacy => pharmacy.Memberships.Where(membership =>
                EF.Property<PersonIdentifier?>(membership, MembershipConfiguration.Person) == person))
            .SingleOrDefaultAsync(pharmacy => pharmacy.Id == id, cancellationToken);
    }

    public Task<Pharmacy?> LoadAsync(
        PharmacyIdentifier id,
        CancellationToken cancellationToken) =>
        context.Set<Pharmacy>().Include(pharmacy => pharmacy.Memberships).SingleOrDefaultAsync(
            pharmacy => pharmacy.Id == id,
            cancellationToken);

    public Task<Pharmacy?> LoadByInvitationAsync(
        InvitationTokenHash hash,
        CancellationToken cancellationToken)
    {
        Ensure.That(hash).IsNotNull();

        // Across every pharmacy: the link names none. The unique index on invitation_links.token_hash finds at most one.
        return context.Set<Pharmacy>()
            .Include(pharmacy => pharmacy.Memberships)
            .SingleOrDefaultAsync(
                pharmacy => pharmacy.Memberships.Any(membership => membership.InvitationLinks.Any(link => link.Hash == hash)),
                cancellationToken);
    }

    public async Task<PagedResult<MyPharmacyDto>> ListWithActiveMemberAsync(
        PersonIdentifier person,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Expression<Func<Membership, bool>> mine = membership =>
            EF.Property<PersonIdentifier?>(membership, MembershipConfiguration.Person) == person
            && membership.Status == MembershipStatus.Active;
        Expression<Func<Pharmacy, bool>> hasMine = pharmacy => pharmacy.Memberships.Any(mine.Compile());
        var pharmacies = context.Set<Pharmacy>().AsNoTracking().Where(hasMine.Splice());
        var total = await pharmacies.CountAsync(cancellationToken);
        var items = await pharmacies
            .OrderBy(pharmacy => pharmacy.Name)
            .ThenBy(pharmacy => pharmacy.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(PharmacyMappings.ToMyPharmacyDtoExpression(mine).Splice())
            .ToListAsync(cancellationToken);
        return new PagedResult<MyPharmacyDto>(items, total, page.Value, pageSize.Value);
    }

    public async Task<PagedResult<PharmacyMemberDto>> ListActiveMembershipsAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var toDto = MembershipMappings.ToPharmacyMemberDtoExpression(
            membership => EF.Property<PersonIdentifier?>(membership, MembershipConfiguration.Person),
            membership => EF.Property<DisplayName?>(membership, MembershipConfiguration.Name),
            membership => EF.Property<Timestamp?>(membership, MembershipConfiguration.StartedAt));
        var memberships = MembershipsOf(pharmacy).Where(membership => membership.Status == MembershipStatus.Active);
        var total = await memberships.CountAsync(cancellationToken);
        var items = await memberships
            .OrderBy(membership => EF.Property<DisplayName?>(membership, MembershipConfiguration.Name))
            .ThenBy(membership => membership.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(toDto.Splice())
            .ToListAsync(cancellationToken);
        return new PagedResult<PharmacyMemberDto>(items, total, page.Value, pageSize.Value);
    }

    public async Task<PagedResult<PharmacyInvitationDto>> ListInvitedMembershipsAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var toDto = MembershipMappings.ToPharmacyInvitationDtoExpression(
            membership => EF.Property<EmailAddress?>(membership, MembershipConfiguration.Email),
            membership => EF.Property<Timestamp?>(membership, MembershipConfiguration.InvitationExpiresAt));

        // Expired invitations stay Invited until someone renews or revokes them, so they are listed too, first.
        var memberships = MembershipsOf(pharmacy).Where(membership => membership.Status == MembershipStatus.Invited);
        var total = await memberships.CountAsync(cancellationToken);
        var items = await memberships
            .OrderBy(membership => EF.Property<Timestamp?>(
                membership,
                MembershipConfiguration.InvitationExpiresAt))
            .ThenBy(membership => membership.Id)
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(toDto.Splice())
            .ToListAsync(cancellationToken);
        return new PagedResult<PharmacyInvitationDto>(items, total, page.Value, pageSize.Value);
    }

    /// <summary>The pharmacy's memberships, by the shadow key the Domain keeps in the aggregate; as stored, for a query.</summary>
    private IQueryable<Membership> MembershipsOf(PharmacyIdentifier pharmacy)
    {
        Ensure.That(pharmacy).IsNotNull();

        return context.Set<Membership>()
            .AsNoTracking()
            .Where(membership => EF.Property<PharmacyIdentifier>(
                membership,
                MembershipConfiguration.PharmacyId) == pharmacy);
    }

    private IQueryable<Pharmacy> WithMemberships() =>
        context.Set<Pharmacy>().AsNoTracking().Include(pharmacy => pharmacy.Memberships);

    public async Task<IReadOnlyList<Pharmacy>> LoadWithMemberAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        Ensure.That(person).IsNotNull();

        return await context.Set<Pharmacy>()
            .Include(pharmacy => pharmacy.Memberships)
            .Where(pharmacy => pharmacy.Memberships.Any(membership =>
                EF.Property<PersonIdentifier?>(membership, MembershipConfiguration.Person) == person))
            .OrderBy(pharmacy => pharmacy.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmailAddress>> AddressesOfAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        Ensure.That(person).IsNotNull();

        var addresses = await context.Set<Membership>()
            .AsNoTracking()
            .Where(membership => EF.Property<PersonIdentifier?>(membership, MembershipConfiguration.Person) == person)
            .Select(membership => EF.Property<EmailAddress?>(membership, MembershipConfiguration.Email))
            .Where(email => email != null)
            .Distinct()
            .ToListAsync(cancellationToken);
        return [.. addresses.OfType<EmailAddress>()];
    }
}
