using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.ListPharmacyInvitations;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>A manager lists the pharmacy's invitations nobody accepted or revoked, open or run out, by expiry; nobody else may.</summary>
public class ListPharmacyInvitationsTests
{
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Ben = PersonIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public async Task A_manager_lists_open_and_expired_invitations_by_expiry()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        var expired = TestPharmacies.Invite(pharmacy, "expired@example.org", TestPharmacies.RegisteredAt.PlusDays(-20));
        var latest = TestPharmacies.Invite(pharmacy, "latest@example.org", TestPharmacies.RegisteredAt);
        var sooner = TestPharmacies.Invite(pharmacy, "sooner@example.org", TestPharmacies.RegisteredAt.PlusDays(-5));
        pharmacy.Stored(store);
        var handler = Handler(store);

        var listPharmacyInvitations = new ListPharmacyInvitations(
            pharmacy.Id,
            Owner,
            Page.First,
            PageSizeOf(2));
        var first = await handler.HandleAsync(listPharmacyInvitations, TestContext.Current.CancellationToken);
        var query = new ListPharmacyInvitations(
            pharmacy.Id,
            Owner,
            PageOf(2),
            PageSizeOf(2));
        var second = await handler.HandleAsync(query, TestContext.Current.CancellationToken);

        (first is PagedResult<PharmacyInvitationDto>).ShouldBeTrue();
        first.ShouldSucceed().Items.Select(invitation => invitation.MembershipId).ShouldBe([expired.Value, sooner.Value]);
        first.ShouldSucceed().TotalCount.ShouldBe(3);
        first.ShouldSucceed().Page.ShouldBe(1);
        first.ShouldSucceed().PageSize.ShouldBe(2);
        (second is PagedResult<PharmacyInvitationDto>).ShouldBeTrue();
        second.ShouldSucceed().Items.ShouldHaveSingleItem().MembershipId.ShouldBe(latest.Value);
        second.ShouldSucceed().TotalCount.ShouldBe(3);
        second.ShouldSucceed().Page.ShouldBe(2);
        second.ShouldSucceed().PageSize.ShouldBe(2);
    }

    [Fact]
    public async Task Each_invitation_shows_membership_email_job_function_role_and_expiry()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        var at = TestPharmacies.RegisteredAt.PlusDays(-3);
        var open = TestPharmacies.Invite(pharmacy, "open@example.org", at);
        var renewed = pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("renewed@example.org"),
            JobFunction.Pka,
            MembershipRole.Manager,
            at.PlusDays(-30),
            InvitationMailLimits.Default).ShouldSucceed();
        var renewedAt = TestPharmacies.RegisteredAt.PlusDays(1);
        (pharmacy.RenewInvitation(renewed, renewedAt, InvitationMailLimits.Default) is Unit).ShouldBeTrue();
        pharmacy.Stored(store);

        var listPharmacyInvitations = new ListPharmacyInvitations(
            pharmacy.Id,
            Owner,
            Page.First,
            PageSize.Default);
        var listed = await Handler(store).HandleAsync(listPharmacyInvitations, TestContext.Current.CancellationToken);

        (listed is PagedResult<PharmacyInvitationDto>).ShouldBeTrue();
        IReadOnlyList<PharmacyInvitationDto> expected =
        [
            new PharmacyInvitationDto(
                open.Value,
                "open@example.org",
                OrganisationJobFunction.Pta,
                OrganisationMembershipRole.Employee,
                at.PlusDays(14).Value),
            new PharmacyInvitationDto(
                renewed.Value,
                "renewed@example.org",
                OrganisationJobFunction.Pka,
                OrganisationMembershipRole.Manager,
                renewedAt.PlusDays(14).Value),
        ];
        listed.ShouldSucceed().Items.ShouldBe(expected);
    }

    [Fact]
    public async Task Active_ended_and_revoked_memberships_are_no_invitations()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        var ben = TestPharmacies.AddMember(pharmacy, Ben, MembershipRole.Employee);
        (pharmacy.EndMembership(ben, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        var revoked = TestPharmacies.Invite(pharmacy, "revoked@example.org");
        (pharmacy.RevokeInvitation(revoked) is Unit).ShouldBeTrue();
        var invited = TestPharmacies.Invite(pharmacy, "invited@example.org");
        pharmacy.Stored(store);

        var listPharmacyInvitations = new ListPharmacyInvitations(
            pharmacy.Id,
            Owner,
            Page.First,
            PageSize.Default);
        var listed = await Handler(store).HandleAsync(listPharmacyInvitations, TestContext.Current.CancellationToken);

        (listed is PagedResult<PharmacyInvitationDto>).ShouldBeTrue();
        listed.ShouldSucceed().Items.ShouldHaveSingleItem().MembershipId.ShouldBe(invited.Value);
        listed.ShouldSucceed().TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task An_employee_may_not_list_the_invitations()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        TestPharmacies.Invite(pharmacy, "invited@example.org");
        pharmacy.Stored(store);

        var listPharmacyInvitations = new ListPharmacyInvitations(
            pharmacy.Id,
            Anna,
            Page.First,
            PageSize.Default);
        var refused = await Handler(store).HandleAsync(listPharmacyInvitations, TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.capability-missing");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Someone_without_an_active_membership_is_told_the_pharmacy_does_not_exist()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        var ben = TestPharmacies.AddMember(pharmacy, Ben, MembershipRole.Manager);
        (pharmacy.EndMembership(ben, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        pharmacy.Stored(store);
        var handler = Handler(store);

        var listPharmacyInvitations = new ListPharmacyInvitations(
            pharmacy.Id,
            PersonIdentifier.From(Guid.CreateVersion7()),
            Page.First,
            PageSize.Default);
        var stranger = await handler.HandleAsync(listPharmacyInvitations, TestContext.Current.CancellationToken);
        var query = new ListPharmacyInvitations(
            pharmacy.Id,
            Ben,
            Page.First,
            PageSize.Default);
        var ended = await handler.HandleAsync(query, TestContext.Current.CancellationToken);

        (stranger is ApiError).ShouldBeTrue();
        stranger.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        stranger.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        (ended is ApiError).ShouldBeTrue();
        ended.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        ended.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_pharmacy_is_not_found()
    {
        var listPharmacyInvitations = new ListPharmacyInvitations(
            PharmacyIdentifier.New(),
            Owner,
            Page.First,
            PageSize.Default);
        var refused = await Handler(new InMemoryPharmacyStore()).HandleAsync(
            listPharmacyInvitations, TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
    }

    private static ListPharmacyInvitationsHandler Handler(InMemoryPharmacyStore store) => new(store);

    private static Page PageOf(int value) =>
        Page.TryFrom(value, out var page) ? page : throw new InvalidOperationException($"{value} is not a page.");

    private static PageSize PageSizeOf(int value) =>
        PageSize.TryFrom(
            value,
            out var pageSize) ? pageSize : throw new InvalidOperationException($"{value} is not a page size.");
}
