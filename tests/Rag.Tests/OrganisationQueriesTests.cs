using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.Integration.Tests;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListMyPharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyInvitations;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyMembers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// Organisation's stores on the organisation service's own migrated database: every query that asks for a membership's
/// person, name, address or expiry, and what each step of a membership's life leaves in its row (#701). The lists go
/// through their handlers: what they answer is what the aggregates map to, and what they read to answer it (#703).
/// Every test has a pharmacy and people of its own.
/// </summary>
public sealed class OrganisationQueriesTests(ApplicationDatabase database) : IAsyncDisposable
{
    private static readonly Timestamp Registered =
        Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));

    private readonly CommandWatch watch = new();
    private readonly List<OrganisationDbContext> contexts = [];
    private readonly PersonIdentifier founder = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier anna = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier berta = PersonIdentifier.From(Guid.CreateVersion7());

    private static PageSize Two =>
        PageSize.TryFrom(2, out var size) ? size : throw new InvalidOperationException("2 is not a page size.");

    private static Page Second =>
        Page.TryFrom(2, out var page) ? page : throw new InvalidOperationException("2 is not a page.");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Active_members_are_listed_by_name_a_page_at_a_time()
    {
        var pharmacy = NewPharmacy();
        var bertas = AddMember(pharmacy, berta, "Berta Braun");
        var annas = AddMember(pharmacy, anna, "Anna Arndt");
        (pharmacy.ChangeMembership(bertas, JobFunction.Pka, MembershipRole.Manager) is Unit).ShouldBeTrue();
        Invite(pharmacy, AddressOf(PersonIdentifier.From(Guid.CreateVersion7())), Registered);
        await SaveAsync(pharmacy);

        var first = await MembersAsync(pharmacy, Page.First);
        var second = await MembersAsync(pharmacy, Second);

        (first.TotalCount, second.TotalCount).ShouldBe((3, 3));
        first.Items.Count.ShouldBe(2);
        IReadOnlyList<PharmacyMemberDto> members = [.. first.Items, .. second.Items];
        members.Select(member => (member.Name, member.PersonId, member.Since)).ShouldBe(
        [
            ("Anna Arndt", anna.Value, Registered.Value),
            ("Berta Braun", berta.Value, Registered.Value),
            ("Olaf Owner", founder.Value, Registered.Value),
        ]);
        var founders = pharmacy.ActiveMembershipOf(founder).ShouldNotBeNull().Id;
        IReadOnlyList<MembershipIdentifier> byName = [annas, bertas, founders];
        members.ShouldBe(byName.Select(id => MembershipOf(pharmacy, id).ToPharmacyMemberDto()));
    }

    [Fact]
    public async Task Open_invitations_are_listed_by_expiry_a_page_at_a_time()
    {
        var pharmacy = NewPharmacy();
        var last = Invite(pharmacy, EmailAddress.From("third@example.org"), Registered.PlusDays(3));
        var earliest = Invite(pharmacy, EmailAddress.From("first@example.org"), Registered.PlusDays(1));
        var middle = Invite(pharmacy, EmailAddress.From("second@example.org"), Registered.PlusDays(2));
        await SaveAsync(pharmacy);

        var first = await InvitationsAsync(pharmacy, Page.First);
        var second = await InvitationsAsync(pharmacy, Second);

        (first.TotalCount, second.TotalCount).ShouldBe((3, 3));
        first.Items.Count.ShouldBe(2);
        IReadOnlyList<PharmacyInvitationDto> invitations = [.. first.Items, .. second.Items];
        invitations.Select(invitation => (invitation.Email, invitation.ExpiresAt)).ShouldBe(
        [
            ("first@example.org", Registered.PlusDays(15).Value),
            ("second@example.org", Registered.PlusDays(16).Value),
            ("third@example.org", Registered.PlusDays(17).Value),
        ]);
        IReadOnlyList<MembershipIdentifier> byExpiry = [earliest, middle, last];
        invitations.ShouldBe(byExpiry.Select(id => MembershipOf(pharmacy, id).ToPharmacyInvitationDto()));
    }

    [Fact]
    public async Task A_persons_pharmacies_are_listed_by_name_with_their_own_membership_in_each()
    {
        var cleo = NewPharmacy("Cleo-Apotheke");
        AddMember(cleo, anna, "Anna Arndt");
        AddMember(cleo, berta, "Berta Braun");
        var adler = NewPharmacy("Adler-Apotheke");
        var managing = AddMember(adler, anna, "Anna Arndt");
        (adler.ChangeMembership(managing, JobFunction.Pharmacist, MembershipRole.Manager) is Unit).ShouldBeTrue();
        var delta = NewPharmacy("Delta-Apotheke");
        var former = AddMember(delta, anna, "Anna Arndt");
        (delta.EndMembership(former, Registered.PlusDays(1)) is Unit).ShouldBeTrue();
        AddMember(delta, anna, "Anna Arndt");
        await SaveAsync(cleo, delta, adler);

        var first = await PharmaciesOfAsync(anna, Page.First);
        var second = await PharmaciesOfAsync(anna, Second);

        first.Items.ShouldBe([AsSeenByAnna(adler), AsSeenByAnna(cleo)]);
        second.Items.ShouldBe([AsSeenByAnna(delta)]);
        first.Items.Select(pharmacy => pharmacy.CanManageMembers).ShouldBe([true, false]);
        (first.TotalCount, second.TotalCount).ShouldBe((3, 3));

        MyPharmacyDto AsSeenByAnna(Pharmacy pharmacy) =>
            pharmacy.ToMyPharmacyDto(pharmacy.ActiveMembershipOf(anna).ShouldNotBeNull());
    }

    [Fact]
    public async Task Only_a_manager_of_the_pharmacy_may_list_its_members_and_its_invitations()
    {
        var pharmacy = NewPharmacy();
        AddMember(pharmacy, anna, "Anna Arndt");
        var ended = AddMember(pharmacy, berta, "Berta Braun");
        (pharmacy.ChangeMembership(ended, JobFunction.Pka, MembershipRole.Manager) is Unit).ShouldBeTrue();
        (pharmacy.EndMembership(ended, Registered.PlusDays(1)) is Unit).ShouldBeTrue();
        // Invited here and a manager elsewhere: an invitation holds no person, so here they are a stranger.
        var invited = PersonIdentifier.From(Guid.CreateVersion7());
        Invite(pharmacy, AddressOf(invited), Registered);
        var elsewhere = NewPharmacy();
        var managing = AddMember(elsewhere, invited, "Ida Illmann");
        (elsewhere.ChangeMembership(managing, JobFunction.Pta, MembershipRole.Manager) is Unit).ShouldBeTrue();
        await SaveAsync(pharmacy, elsewhere);
        var outsider = PersonIdentifier.From(Guid.CreateVersion7());

        await ShouldBeRefusedAsync(pharmacy.Id, anna, "organisation.capability-missing");
        await ShouldBeRefusedAsync(pharmacy.Id, berta, "organisation.pharmacy-not-found");
        await ShouldBeRefusedAsync(pharmacy.Id, invited, "organisation.pharmacy-not-found");
        await ShouldBeRefusedAsync(pharmacy.Id, outsider, "organisation.pharmacy-not-found");
        await ShouldBeRefusedAsync(PharmacyIdentifier.New(), founder, "organisation.pharmacy-not-found");
    }

    /// <summary>Rows the Domain never writes, as a hand edit leaves them: a list fails rather than showing a gap (#701).</summary>
    [Fact]
    public async Task A_membership_without_what_its_status_needs_fails_the_list_and_is_named()
    {
        var pharmacy = NewPharmacy();
        var nameless = AddMember(pharmacy, anna, "Anna Arndt");
        var endless = Invite(pharmacy, EmailAddress.From("invited@example.org"), Registered);
        await SaveAsync(pharmacy);
        await NewContext().Database.ExecuteSqlAsync(
            $"""
            UPDATE organisation.memberships SET name = NULL WHERE id = {nameless.Value};
            UPDATE organisation.memberships SET invitation_expires_at = NULL WHERE id = {endless.Value};
            """,
            CancellationToken);

        var members = await Should.ThrowAsync<UnreachableException>(() => MembersAsync(pharmacy, Page.First));
        var invitations = await Should.ThrowAsync<UnreachableException>(() => InvitationsAsync(pharmacy, Page.First));

        members.Message.ShouldBe($"Membership {nameless.Value} is Active but holds no Name.");
        invitations.Message.ShouldBe($"Membership {endless.Value} is Invited but holds no InvitationExpiresAt.");
    }

    [Fact]
    public async Task The_list_of_members_reads_no_address_and_no_link_but_the_callers()
    {
        var pharmacy = await SavedWithAMemberAndAnInvitationAsync();

        (await MembersAsync(pharmacy, Page.First)).Items.Count.ShouldBe(2);

        ShouldReadOnlyTheCallers("email");
        ShouldReadOnlyTheCallers("token_hash");
    }

    [Fact]
    public async Task The_list_of_invitations_reads_no_member_and_no_link_but_the_callers()
    {
        var pharmacy = await SavedWithAMemberAndAnInvitationAsync();

        (await InvitationsAsync(pharmacy, Page.First)).Items.ShouldHaveSingleItem();

        ShouldReadOnlyTheCallers("started_at");
        ShouldReadOnlyTheCallers("token_hash");
    }

    [Fact]
    public async Task A_persons_pharmacies_are_listed_without_any_address_or_link()
    {
        var pharmacy = await SavedWithAMemberAndAnInvitationAsync();

        (await PharmaciesOfAsync(founder, Page.First)).Items.ShouldHaveSingleItem().Id.ShouldBe(pharmacy.Id.Value);

        Reading("job_function").ShouldNotBeEmpty();
        Reading("email").ShouldBeEmpty();
        Reading("started_at").ShouldBeEmpty();
        Reading("token_hash").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_person_finds_the_pharmacies_they_are_active_in_and_an_erasure_every_one_they_were_in()
    {
        var active = NewPharmacy();
        var annas = AddMember(active, anna, "Anna Arndt");
        var left = NewPharmacy();
        (left.EndMembership(AddMember(left, anna, "Anna Arndt"), Registered.PlusDays(1)) is Unit).ShouldBeTrue();
        var strange = NewPharmacy();
        Invite(strange, AddressOf(anna), Registered);
        await SaveAsync(active, left, strange);

        var listed = await PharmaciesOfAsync(anna, Page.First);
        var loaded = await Pharmacies().LoadWithMemberAsync(anna, CancellationToken);

        listed.TotalCount.ShouldBe(1);
        listed.Items.Select(pharmacy => pharmacy.Id).ShouldBe([active.Id.Value]);
        loaded.Select(pharmacy => pharmacy.Id).ShouldBe([active.Id, left.Id], ignoreOrder: true);
        listed.Items[0].MembershipId.ShouldBe(annas.Value);
        MembershipOf(active, annas).ToPharmacyMemberDto().Name.ShouldBe("Anna Arndt");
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
        context.Add(Erasure.Request(ErasureIdentifier.New(), anna, founder, Registered));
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

    private static EmailAddress AddressOf(PersonIdentifier person) => EmailAddress.From($"{person.Value:N}@example.org");

    private static MembershipIdentifier Invite(
        Pharmacy pharmacy,
        EmailAddress email,
        Timestamp at)
    {
        var membership = MembershipIdentifier.New();
        (pharmacy.Invite(
            membership,
            email,
            JobFunction.Pta,
            MembershipRole.Employee,
            at,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        return membership;
    }

    private static MembershipIdentifier AddMember(
        Pharmacy pharmacy,
        PersonIdentifier person,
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

    private static Membership MembershipOf(
        Pharmacy pharmacy,
        MembershipIdentifier id) =>
        pharmacy.Memberships.Single(membership => membership.Id == id);

    /// <summary>The commands that name the column, on its own and not as a part of another name.</summary>
    private List<string> Reading(string column) =>
        [.. watch.Commands.Where(command => command.Split(' ', ',', '.', '(', ')', '\n', '\r').Contains(column))];

    /// <summary>Every command that names the column asks for one person's memberships, and at least one was sent at all.</summary>
    private void ShouldReadOnlyTheCallers(string column)
    {
        watch.Commands.ShouldNotBeEmpty();
        Reading(column).ShouldAllBe(command => command.Contains("person_id = ", StringComparison.Ordinal));
    }

    /// <summary>Both lists refuse the person with the code.</summary>
    private async Task ShouldBeRefusedAsync(
        PharmacyIdentifier pharmacy,
        PersonIdentifier by,
        string code)
    {
        var members = new ListPharmacyMembers(pharmacy, by, Page.First, Two);
        var invitations = new ListPharmacyInvitations(pharmacy, by, Page.First, Two);

        var membersHandler = new ListPharmacyMembersHandler(Pharmacies());
        var invitationsHandler = new ListPharmacyInvitationsHandler(Pharmacies());

        var listed = await membersHandler.HandleAsync(members, CancellationToken);
        var invited = await invitationsHandler.HandleAsync(invitations, CancellationToken);

        listed.ShouldBeRefused().Code.ShouldBe(code);
        invited.ShouldBeRefused().Code.ShouldBe(code);
    }

    private async Task<PagedResult<PharmacyMemberDto>> MembersAsync(
        Pharmacy pharmacy,
        Page page)
    {
        var query = new ListPharmacyMembers(pharmacy.Id, founder, page, Two);
        var handler = new ListPharmacyMembersHandler(Pharmacies());
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private async Task<PagedResult<PharmacyInvitationDto>> InvitationsAsync(
        Pharmacy pharmacy,
        Page page)
    {
        var query = new ListPharmacyInvitations(pharmacy.Id, founder, page, Two);
        var handler = new ListPharmacyInvitationsHandler(Pharmacies());
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    private async Task<PagedResult<MyPharmacyDto>> PharmaciesOfAsync(
        PersonIdentifier person,
        Page page)
    {
        var query = new ListMyPharmacies(person, page, Two);
        var handler = new ListMyPharmaciesHandler(Pharmacies());
        return (await handler.HandleAsync(query, CancellationToken)).ShouldSucceed();
    }

    /// <summary>A pharmacy with its founder, Anna and an open invitation with a link; what is read from here on is watched.</summary>
    private async Task<Pharmacy> SavedWithAMemberAndAnInvitationAsync()
    {
        var pharmacy = NewPharmacy();
        AddMember(pharmacy, anna, "Anna Arndt");
        var invited = Invite(pharmacy, EmailAddress.From("invited@example.org"), Registered);
        var token = InvitationToken.From(RandomNumberGenerator.GetHexString(64));
        (pharmacy.IssueInvitationLink(invited, token, Registered) is Timestamp).ShouldBeTrue();
        await SaveAsync(pharmacy);
        watch.Commands.Clear();
        return pharmacy;
    }

    private Pharmacy NewPharmacy(string name = "Stadt-Apotheke") =>
        Pharmacy.Register(
            PharmacyIdentifier.New(),
            PharmacyName.From(name),
            MembershipIdentifier.New(),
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
    private Task<string> RowOfAsync(MembershipIdentifier membership) =>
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
            .AddInterceptors(watch)
            .Options;
        var context = new OrganisationDbContext(options, NoReactions.Dependencies());
        contexts.Add(context);
        return context;
    }
}
