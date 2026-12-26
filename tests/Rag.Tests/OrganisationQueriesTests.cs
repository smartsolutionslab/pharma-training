using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.Integration.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// Organisation's stores on the organisation service's own migrated database: every query that asks for a membership's
/// person, name, address or expiry, and what each step of a membership's life leaves in its row (#701). Every test has
/// a pharmacy and people of its own.
/// </summary>
public sealed class OrganisationQueriesTests(ApplicationDatabase database) : IAsyncDisposable
{
    private static readonly Timestamp Registered =
        Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    private readonly List<OrganisationDbContext> contexts = [];
    private readonly PersonId founder = PersonId.From(Guid.CreateVersion7());
    private readonly PersonId anna = PersonId.From(Guid.CreateVersion7());
    private readonly PersonId berta = PersonId.From(Guid.CreateVersion7());

    private static PageSize Two =>
        PageSize.TryFrom(2, out var size) ? size : throw new InvalidOperationException("2 is not a page size.");

    private static Page Second =>
        Page.TryFrom(2, out var page) ? page : throw new InvalidOperationException("2 is not a page.");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Active_members_are_listed_by_name_a_page_at_a_time()
    {
        var pharmacy = NewPharmacy();
        AddMember(pharmacy, berta, "Berta Braun");
        AddMember(pharmacy, anna, "Anna Arndt");
        Invite(pharmacy, AddressOf(PersonId.From(Guid.CreateVersion7())), Registered);
        await SaveAsync(pharmacy);

        var first = await Pharmacies().ListActiveMembershipsAsync(pharmacy.Id, Page.First, Two, CancellationToken);
        var second = await Pharmacies().ListActiveMembershipsAsync(pharmacy.Id, Second, Two, CancellationToken);

        first.TotalCount.ShouldBe(3);
        IReadOnlyList<PharmacyMemberDto> members = [.. first.Items.Concat(second.Items).Select(member => member.ToPharmacyMemberDto())];
        members.Select(member => (member.Name, member.PersonId, member.Since)).ShouldBe(
        [
            ("Anna Arndt", anna.Value, Registered.Value),
            ("Berta Braun", berta.Value, Registered.Value),
            ("Olaf Owner", founder.Value, Registered.Value),
        ]);
    }

    [Fact]
    public async Task Open_invitations_are_listed_by_expiry_a_page_at_a_time()
    {
        var pharmacy = NewPharmacy();
        Invite(pharmacy, EmailAddress.From("third@example.org"), Registered.PlusDays(3));
        Invite(pharmacy, EmailAddress.From("first@example.org"), Registered.PlusDays(1));
        Invite(pharmacy, EmailAddress.From("second@example.org"), Registered.PlusDays(2));
        await SaveAsync(pharmacy);

        var first = await Pharmacies().ListInvitedMembershipsAsync(pharmacy.Id, Page.First, Two, CancellationToken);
        var second = await Pharmacies().ListInvitedMembershipsAsync(pharmacy.Id, Second, Two, CancellationToken);

        first.TotalCount.ShouldBe(3);
        IReadOnlyList<PharmacyInvitationDto> invitations =
            [.. first.Items.Concat(second.Items).Select(invitation => invitation.ToPharmacyInvitationDto())];
        invitations.Select(invitation => (invitation.Email, invitation.ExpiresAt)).ShouldBe(
        [
            ("first@example.org", Registered.PlusDays(15).Value),
            ("second@example.org", Registered.PlusDays(16).Value),
            ("third@example.org", Registered.PlusDays(17).Value),
        ]);
    }

    [Fact]
    public async Task A_person_finds_the_pharmacies_they_are_active_in_and_an_erasure_every_one_they_were_in()
    {
        var active = NewPharmacy();
        AddMember(active, anna, "Anna Arndt");
        var left = NewPharmacy();
        (left.EndMembership(AddMember(left, anna, "Anna Arndt"), Registered.PlusDays(1)) is Unit).ShouldBeTrue();
        var strange = NewPharmacy();
        Invite(strange, AddressOf(anna), Registered);
        await SaveAsync(active, left, strange);

        var listed = await Pharmacies().ListWithActiveMemberAsync(anna, Page.First, Two, CancellationToken);
        var loaded = await Pharmacies().LoadWithMemberAsync(anna, CancellationToken);

        listed.TotalCount.ShouldBe(1);
        listed.Items.Select(pharmacy => pharmacy.Id).ShouldBe([active.Id]);
        loaded.Select(pharmacy => pharmacy.Id).ShouldBe([active.Id, left.Id], ignoreOrder: true);
        listed.Items[0].ActiveMembershipOf(anna).ShouldNotBeNull().ToPharmacyMemberDto().Name.ShouldBe("Anna Arndt");
    }

    [Fact]
    public async Task A_persons_addresses_are_read_once_each_until_they_are_forgotten()
    {
        var one = NewPharmacy();
        var ended = AddMember(one, anna, "Anna Arndt");
        var other = NewPharmacy();
        AddMember(other, anna, "Anna Arndt");
        await SaveAsync(one, other);

        (await Pharmacies().AddressesOfAsync(anna, CancellationToken)).ShouldBe([AddressOf(anna)]);

        foreach (var pharmacy in new[] { one, other })
        {
            (pharmacy.ReleaseForErasure(anna, [AddressOf(anna)], Registered.PlusDays(1)) is Unit).ShouldBeTrue();
            pharmacy.ForgetPerson(anna, [AddressOf(anna)]).ShouldBeEmpty();
        }

        await SaveChangesAsync();

        (await Pharmacies().AddressesOfAsync(anna, CancellationToken)).ShouldBeEmpty();
        (await RowOfAsync(ended)).ShouldBe("Ended email:- name:- person:yes expires:- requested:2027-03-01 started:2027-03-01 ended:2027-03-02");
    }

    [Fact]
    public async Task An_address_is_pending_only_where_the_person_being_erased_was_a_member()
    {
        var pharmacy = NewPharmacy();
        AddMember(pharmacy, anna, "Anna Arndt");
        var strange = NewPharmacy();
        await SaveAsync(pharmacy, strange);
        var context = NewContext();
        context.Add(Erasure.Request(ErasureId.New(), anna, founder, Registered));
        await context.SaveChangesAsync(CancellationToken);
        var erasures = new ErasureStore(NewContext());

        (await erasures.IsPendingForAddressAsync(pharmacy.Id, AddressOf(anna), CancellationToken)).ShouldBeTrue();
        (await erasures.IsPendingForAddressAsync(strange.Id, AddressOf(anna), CancellationToken)).ShouldBeFalse();
        (await erasures.IsPendingForAddressAsync(pharmacy.Id, AddressOf(founder), CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task Each_step_of_a_membership_leaves_the_same_row()
    {
        var pharmacy = NewPharmacy();
        var invited = Invite(pharmacy, EmailAddress.From("invited@example.org"), Registered);
        var revoked = Invite(pharmacy, EmailAddress.From("revoked@example.org"), Registered);
        (pharmacy.RevokeInvitation(revoked) is Unit).ShouldBeTrue();
        var active = AddMember(pharmacy, anna, "Anna Arndt");
        var ended = AddMember(pharmacy, berta, "Berta Braun");
        (pharmacy.EndMembership(ended, Registered.PlusDays(2)) is Unit).ShouldBeTrue();
        await SaveAsync(pharmacy);

        (await RowOfAsync(invited)).ShouldBe(
            "Invited email:invited@example.org name:- person:- expires:2027-03-15 requested:2027-03-01 started:- ended:-");
        (await RowOfAsync(revoked)).ShouldBe(
            "Revoked email:revoked@example.org name:- person:- expires:2027-03-15 requested:2027-03-01 started:- ended:-");
        (await RowOfAsync(active)).ShouldBe(
            $"Active email:{AddressOf(anna).Value} name:Anna Arndt person:yes expires:- requested:2027-03-01 started:2027-03-01 ended:-");
        (await RowOfAsync(ended)).ShouldBe(
            $"Ended email:{AddressOf(berta).Value} name:Berta Braun person:yes expires:- requested:2027-03-01 started:2027-03-01 ended:2027-03-03");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var context in contexts)
        {
            await context.DisposeAsync();
        }
    }

    private static EmailAddress AddressOf(PersonId person) => EmailAddress.From($"{person.Value:N}@example.org");

    private static MembershipId Invite(
        Pharmacy pharmacy,
        EmailAddress email,
        Timestamp at)
    {
        var membership = MembershipId.New();
        (pharmacy.Invite(
            membership,
            email,
            JobFunction.Pta,
            MembershipRole.Employee,
            at,
            InvitationMailLimits.Default) is MembershipId).ShouldBeTrue();
        return membership;
    }

    private static MembershipId AddMember(
        Pharmacy pharmacy,
        PersonId person,
        string name)
    {
        var membership = Invite(pharmacy, AddressOf(person), Registered);
        var token = InvitationToken.From(RandomNumberGenerator.GetHexString(64));
        (pharmacy.IssueInvitationLink(membership, token, Registered) is Timestamp).ShouldBeTrue();
        (pharmacy.AcceptInvitation(
            token,
            person,
            DisplayName.From(name),
            AddressOf(person),
            Registered) is Unit).ShouldBeTrue();
        return membership;
    }

    private Pharmacy NewPharmacy() =>
        Pharmacy.Register(
            PharmacyId.New(),
            PharmacyName.From("Stadt-Apotheke"),
            MembershipId.New(),
            founder,
            DisplayName.From("Olaf Owner"),
            AddressOf(founder),
            JobFunction.Pharmacist,
            Registered);

    private PharmacyStore Pharmacies() => new(NewContext());

    private async Task SaveAsync(params Pharmacy[] pharmacies)
    {
        var context = NewContext();
        foreach (var pharmacy in pharmacies)
        {
            pharmacy.ClearDomainEvents();
            context.Add(pharmacy);
        }

        await context.SaveChangesAsync(CancellationToken);
    }

    /// <summary>Saves what changed on the pharmacies the first <see cref="SaveAsync"/> tracks.</summary>
    private async Task SaveChangesAsync()
    {
        foreach (var pharmacy in contexts[0].ChangeTracker.Entries<Pharmacy>())
        {
            pharmacy.Entity.ClearDomainEvents();
        }

        await contexts[0].SaveChangesAsync(CancellationToken);
    }

    /// <summary>The membership's lifecycle columns as they are stored, <c>-</c> for none.</summary>
    private Task<string> RowOfAsync(MembershipId membership) =>
        NewContext().Database.SqlQuery<string>(
            $"""
            SELECT status
                || ' email:' || coalesce(email, '-')
                || ' name:' || coalesce(name, '-')
                || ' person:' || CASE WHEN person_id IS NULL THEN '-' ELSE 'yes' END
                || ' expires:' || coalesce(to_char(invitation_expires_at AT TIME ZONE 'UTC', 'YYYY-MM-DD'), '-')
                || ' requested:' || coalesce(to_char(invitation_requested_at AT TIME ZONE 'UTC', 'YYYY-MM-DD'), '-')
                || ' started:' || coalesce(to_char(started_at AT TIME ZONE 'UTC', 'YYYY-MM-DD'), '-')
                || ' ended:' || coalesce(to_char(ended_at AT TIME ZONE 'UTC', 'YYYY-MM-DD'), '-') AS "Value"
            FROM organisation.memberships WHERE id = {membership.Value}
            """).SingleAsync(CancellationToken);

    private OrganisationDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<OrganisationDbContext>()
            .UseNpgsql(database.ServiceDatabases["organisation"])
            .Options;
        var context = new OrganisationDbContext(options, NoReactions.Dependencies());
        contexts.Add(context);
        return context;
    }
}
