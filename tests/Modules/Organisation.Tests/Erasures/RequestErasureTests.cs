using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RequestErasure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// Support requests a person's erasure (#115): their active memberships end and are announced, the open invitations to
/// their addresses are revoked, the erasure is logged and its confirmation mail requested, all in one commit; refused
/// while the person is a pharmacy's last active manager. Only pharmacies where the person is or was a member are touched
/// (#513, owner decision A).
/// </summary>
public class RequestErasureTests
{
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly PersonIdentifier Support = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier OtherSupport = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    private readonly InMemoryPharmacyStore store = new();
    private readonly FakeTimeProvider time = new(Start);

    [Fact]
    public async Task The_last_active_manager_is_refused_with_its_code_and_nothing_is_saved_or_published()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var managed = TestPharmacies.Register(person, "Einzige-Leitung-Apotheke").Stored(store);
        var founder = TestPharmacies.FounderOf(managed);

        var refused = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-refused-last-manager");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        managed.Membership(founder).Status.ShouldBe(MembershipStatus.Active);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
        store.StoredErasures.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_last_active_manager_of_one_pharmacy_is_refused_though_an_employee_elsewhere()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var elsewhere = TestPharmacies.Register(Owner, "Markt-Apotheke");
        var employee = TestPharmacies.AddMember(elsewhere, person, MembershipRole.Employee);
        elsewhere.Stored(store);
        TestPharmacies.Register(person, "Einzige-Leitung-Apotheke").Stored(store);

        var refused = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-refused-last-manager");
        elsewhere.Membership(employee).Status.ShouldBe(
            MembershipStatus.Active,
            "a refusal ends no membership, not even in a pharmacy checked before the refusing one");
        elsewhere.DomainEvents.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
        store.StoredErasures.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_manager_with_a_second_manager_is_released()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Manager);
        pharmacy.Stored(store);

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        pharmacy.Membership(membership).Status.ShouldBe(MembershipStatus.Ended);
        store.Published.OfType<MembershipEndedV1>().ShouldHaveSingleItem()
            .ShouldBe(new MembershipEndedV1(membership.Value, person.Value, pharmacy.Id.Value, Start));
    }

    [Fact]
    public async Task An_employee_is_released_and_each_ended_membership_is_announced()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var first = TestPharmacies.Register(Owner, "Stadt-Apotheke");
        var inFirst = TestPharmacies.AddMember(first, person, MembershipRole.Employee);
        first.Stored(store);
        var second = TestPharmacies.Register(Owner, "Markt-Apotheke");
        var inSecond = TestPharmacies.AddMember(second, person, MembershipRole.Employee);
        second.Stored(store);

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        first.Membership(inFirst).Status.ShouldBe(MembershipStatus.Ended);
        second.Membership(inSecond).Status.ShouldBe(MembershipStatus.Ended);
        IEnumerable<MembershipEndedV1> expected =
        [
            new MembershipEndedV1(inFirst.Value, person.Value, first.Id.Value, Start),
            new MembershipEndedV1(inSecond.Value, person.Value, second.Id.Value, Start),
        ];
        store.Published.OfType<MembershipEndedV1>().ShouldBe(expected, ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Open_invitations_to_the_persons_addresses_are_revoked_where_they_are_or_were_a_member()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var home = TestPharmacies.Register(Owner, "Stadt-Apotheke");
        var membership = TestPharmacies.AddMember(home, person, MembershipRole.Employee);
        var address = home.Membership(membership).Active().Email;
        home.Stored(store);
        var second = TestPharmacies.Register(Owner, "Markt-Apotheke");
        var former = TestPharmacies.AddMember(second, person, MembershipRole.Employee);
        (second.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        var toPersonInSecond = TestPharmacies.Invite(second, address.Value, TestPharmacies.RegisteredAt.PlusDays(2));
        var toSomeoneElse = TestPharmacies.Invite(second, "someone-else@example.org");
        second.Stored(store);
        var third = TestPharmacies.Register(Owner, "Rosen-Apotheke");
        var toAddressInThird = TestPharmacies.Invite(third, address.Value);
        third.Stored(store);

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        second.Membership(toPersonInSecond).Status.ShouldBe(MembershipStatus.Revoked, "the person was a member there");
        second.Membership(toSomeoneElse).Status.ShouldBe(MembershipStatus.Invited);
        var open = third.Membership(toAddressInThird);
        open.Status.ShouldBe(
            MembershipStatus.Invited,
            "the person never belonged to the third pharmacy, so its invitation to the address stays open (#513, owner decision A)");
        open.Invited().Email.ShouldBe(address);
        third.DomainEvents.ShouldBeEmpty();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task The_erasure_is_logged_with_the_staff_actor_and_the_mail_is_requested()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.Stored(store);

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        var erasure = store.StoredErasures.ShouldHaveSingleItem();
        erasure.Id.Value.ShouldBe(requested.ShouldSucceed().Id.Value);
        requested.ShouldSucceed().Outcome.ShouldBe(ErasureRequestOutcome.Logged);
        erasure.Pending().Person.ShouldBe(
            person,
            "the pending erasure holds its person, so a second request finds it (#514)");
        erasure.RequestedBy.ShouldBe(Support);
        erasure.RequestedAt.ShouldBe(Timestamp.From(Start));
        erasure.Confirmation().ShouldBe(ErasureConfirmation.Pending);
        erasure.ConfirmationHandledAt().ShouldBeNull();
        erasure.Steps.ShouldBeEmpty();
        store.Published.OfType<ErasureConfirmationMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(new ErasureConfirmationMailRequestedV1(requested.ShouldSucceed().Id.Value, person.Value));
        store.Published.OfType<PersonErasureRequestedV1>().ShouldBeEmpty("the erasure is announced once its confirmation is mailed");
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task Names_and_addresses_stay_until_the_confirmation_is_mailed()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee, name: "Erika Erased");
        var address = pharmacy.Membership(membership).Active().Email;
        pharmacy.Stored(store);

        ((await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken)) is RequestedErasure).ShouldBeTrue();

        pharmacy.Membership(membership).Ended().Name.ShouldBe(DisplayName.From("Erika Erased"));
        pharmacy.Membership(membership).Ended().Email.ShouldBe(address);
    }

    [Fact]
    public async Task An_unknown_person_is_erased_with_nothing_to_release()
    {
        var stranger = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var member = TestPharmacies.AddMember(
            pharmacy,
            PersonIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Employee);
        pharmacy.Stored(store);

        var requested = await Handler().HandleAsync(
            new RequestErasure(stranger, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        pharmacy.Membership(member).Status.ShouldBe(MembershipStatus.Active);
        store.Published.ShouldHaveSingleItem().ShouldBe(new ErasureConfirmationMailRequestedV1(
            requested.ShouldSucceed().Id.Value,
            stranger.Value));
        store.StoredErasures.ShouldHaveSingleItem().Id.Value.ShouldBe(requested.ShouldSucceed().Id.Value);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_lost_race_answers_concurrent_save()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.Stored(store);
        store.LoseNextCommit(new VersionMovedOn());

        var lost = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (lost is ApiError).ShouldBeTrue();
        lost.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        lost.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Published.ShouldBeEmpty();
        store.StoredErasures.ShouldBeEmpty();
    }

    // #514, owner decision 1: a second request for a person whose erasure is pending answers that erasure.
    [Fact]
    public async Task A_second_request_while_one_is_pending_answers_that_erasure_and_creates_nothing()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.Stored(store);
        var pending = StoredErasure(person, Support, Start.AddMinutes(-5));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        requested.ShouldSucceed().ShouldBe(new RequestedErasure(pending.Id, ErasureRequestOutcome.FoundPending));
        store.StoredErasures.ShouldHaveSingleItem().ShouldBeSameAs(pending);
        pharmacy.Membership(membership).Status.ShouldBe(
            MembershipStatus.Active,
            "the pending answer changes no pharmacy");
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_pending_erasure_is_answered_before_any_pharmacy_is_checked()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var managed = TestPharmacies.Register(person, "Einzige-Leitung-Apotheke").Stored(store);
        var founder = TestPharmacies.FounderOf(managed);
        var pending = StoredErasure(person, Support, Start.AddMinutes(-5));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue("the pending erasure is the answer, although the person is now the last manager");
        requested.ShouldSucceed().ShouldBe(new RequestedErasure(pending.Id, ErasureRequestOutcome.FoundPending));
        managed.Membership(founder).Status.ShouldBe(MembershipStatus.Active);
        managed.DomainEvents.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_pending_erasure_of_another_person_answers_nothing()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var someoneElses = StoredErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support, Start.AddMinutes(-5));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        requested.ShouldSucceed().Outcome.ShouldBe(ErasureRequestOutcome.Logged);
        requested.ShouldSucceed().Id.Value.ShouldNotBe(someoneElses.Id.Value);
        store.StoredErasures.Count.ShouldBe(2);
        store.StoredErasures.Single(erasure => erasure.Id.Value == requested.ShouldSucceed().Id.Value).Pending().Person.ShouldBe(person);
        store.Commits.ShouldBe(1);
    }

    /// <summary>#539: after the confirmation and before the account's step, the erasure is still the person's, so it is answered.</summary>
    [Fact]
    public async Task A_request_after_the_confirmation_and_before_the_accounts_step_answers_that_erasure()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var handled = StoredErasure(person, Support, Start.AddMinutes(-30));
        handled.ConfirmationHandled(ErasureConfirmation.NoAddress, Timestamp.From(Start.AddMinutes(-29)));
        handled.CompleteStep(ErasureModule.Organisation, Timestamp.From(Start.AddMinutes(-29)));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        requested.ShouldSucceed().Outcome.ShouldBe(ErasureRequestOutcome.FoundPending);
        requested.ShouldSucceed().Id.Value.ShouldBe(handled.Id.Value);
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_request_after_the_accounts_step_completed_creates_a_new_erasure()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var handled = StoredErasure(person, Support, Start.AddMinutes(-30));
        handled.ConfirmationHandled(ErasureConfirmation.NoAddress, Timestamp.From(Start.AddMinutes(-29)));
        handled.CompleteStep(ErasureModule.Keycloak, Timestamp.From(Start.AddMinutes(-28)));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        requested.ShouldSucceed().Outcome.ShouldBe(ErasureRequestOutcome.Logged);
        requested.ShouldSucceed().Id.Value.ShouldNotBe(handled.Id.Value);
        var created = store.StoredErasures.Single(erasure => erasure.Id.Value == requested.ShouldSucceed().Id.Value);
        created.Pending().Person.ShouldBe(person, "the new erasure is pending, so it holds its person");
        handled.Person().ShouldBeNull();
        store.Published.OfType<ErasureConfirmationMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(new ErasureConfirmationMailRequestedV1(requested.ShouldSucceed().Id.Value, person.Value));
        store.Commits.ShouldBe(1);
    }

    // #514, owner decision 3: one actor starting more than the threshold of erasures within the window alerts the owner.
    [Fact]
    public async Task Five_erasures_by_one_actor_within_the_window_request_no_alert()
    {
        ErasuresBy(Support, 4, Start.AddMinutes(-59));

        var fifth = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        (fifth is RequestedErasure).ShouldBeTrue();
        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldBeEmpty("five erasures within the hour are not more than five");

        var sixth = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(new ErasureAlertMailRequestedV1(sixth.ShouldSucceed().Id.Value, Support.Value, Start, 6, Hour));
    }

    /// <summary>
    /// #514's review: two requests by one actor at once must not both count the same four and stay below the threshold,
    /// so the requester is held, until the commit, before their erasures are counted.
    /// </summary>
    [Fact]
    public async Task The_requester_is_held_before_their_erasures_are_counted()
    {
        await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.RequesterSteps.ShouldBe(["hold", "count"]);
    }

    [Fact]
    public async Task The_sixth_erasure_by_one_actor_within_the_window_requests_the_alert_mail()
    {
        ErasuresBy(Support, 5, Start.AddMinutes(-59));
        var person = PersonIdentifier.From(Guid.CreateVersion7());

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        requested.ShouldSucceed().Outcome.ShouldBe(ErasureRequestOutcome.Logged);
        var alert = new ErasureAlertMailRequestedV1(requested.ShouldSucceed().Id.Value, Support.Value, Start, 6, Hour);
        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem().ShouldBe(alert);
        store.Published.OfType<ErasureConfirmationMailRequestedV1>().ShouldHaveSingleItem();
        store.Commits.ShouldBe(1, "the alert is requested in the erasure's own commit");
    }

    [Fact]
    public async Task Every_erasure_beyond_the_threshold_requests_an_alert()
    {
        ErasuresBy(Support, 6, Start.AddMinutes(-30));

        var requested = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        var alert = new ErasureAlertMailRequestedV1(requested.ShouldSucceed().Id.Value, Support.Value, Start, 7, Hour);
        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem().ShouldBe(alert);
    }

    [Fact]
    public async Task Erasures_at_or_before_the_window_start_are_not_counted()
    {
        ErasuresBy(Support, 5, Start.AddMinutes(-60));
        ErasuresBy(Support, 5, Start.AddMinutes(-61));
        ErasuresBy(Support, 5, Start.AddMinutes(-59).AddSeconds(-59));

        var requested = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(
                new ErasureAlertMailRequestedV1(requested.ShouldSucceed().Id.Value, Support.Value, Start, 6, Hour),
                "only the five strictly inside the hour and the new one count");
    }

    [Fact]
    public async Task Erasures_by_another_actor_are_not_counted()
    {
        ErasuresBy(OtherSupport, 10, Start.AddMinutes(-10));
        ErasuresBy(Support, 5, Start.AddMinutes(-10));

        var requested = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(
                new ErasureAlertMailRequestedV1(requested.ShouldSucceed().Id.Value, Support.Value, Start, 6, Hour),
                "the other account's ten erasures count for it, not for this one");
    }

    [Fact]
    public async Task A_pending_answer_requests_no_alert()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        ErasuresBy(Support, 5, Start.AddMinutes(-10));
        var pending = StoredErasure(person, Support, Start.AddMinutes(-5));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        requested.ShouldSucceed().ShouldBe(new RequestedErasure(pending.Id, ErasureRequestOutcome.FoundPending));
        store.Published.ShouldBeEmpty("a pending answer creates nothing, so it counts nothing and alerts nothing");
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_refused_request_requests_no_alert()
    {
        var lastManager = PersonIdentifier.From(Guid.CreateVersion7());
        TestPharmacies.Register(lastManager, "Einzige-Leitung-Apotheke").Stored(store);
        ErasuresBy(Support, 5, Start.AddMinutes(-10));

        var refused = await Handler().HandleAsync(
            new RequestErasure(lastManager, Support),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        store.Published.ShouldBeEmpty();

        var requested = await Handler().HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(
                new ErasureAlertMailRequestedV1(requested.ShouldSucceed().Id.Value, Support.Value, Start, 6, Hour),
                "the refused request was not counted");
    }

    [Fact]
    public async Task The_threshold_and_window_come_from_the_settings()
    {
        var window = TimeSpan.FromMinutes(10);
        var settings = new ErasureAlertSettings { Threshold = 2, Window = window };
        ErasuresBy(Support, 3, Start.AddMinutes(-11));
        ErasuresBy(Support, 1, Start.AddMinutes(-9));

        var second = await Handler(settings).HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        (second is RequestedErasure).ShouldBeTrue();
        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldBeEmpty("two within ten minutes are not more than two");

        var third = await Handler(settings).HandleAsync(
            new RequestErasure(PersonIdentifier.From(Guid.CreateVersion7()), Support),
            TestContext.Current.CancellationToken);

        store.Published.OfType<ErasureAlertMailRequestedV1>().ShouldHaveSingleItem()
            .ShouldBe(new ErasureAlertMailRequestedV1(third.ShouldSucceed().Id.Value, Support.Value, Start, 3, window));
    }

    /// <summary>
    /// #513: the request holds the person before it looks up their pending erasure, and each of their addresses before it
    /// reads a pharmacy, so an invitation, an accept or a registration for them commits either before it, and is seen, or
    /// after it, and is refused.
    /// </summary>
    [Fact]
    public async Task The_person_and_their_addresses_are_held_before_any_pharmacy_is_read()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var home = TestPharmacies.Register(Owner, "Stadt-Apotheke");
        var membership = TestPharmacies.AddMember(home, person, MembershipRole.Employee);
        var first = home.Membership(membership).Active().Email;
        home.Stored(store);
        var second = EmailAddress.From($"erika-{person.Value:N}@example.net");
        var elsewhere = TestPharmacies.Register(Owner, "Markt-Apotheke");
        var former = AcceptAs(elsewhere, person, second);
        (elsewhere.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        elsewhere.Stored(store);
        var held = string.Join(
            ',',
            new[] { first, second }.OrderBy(address => InvitationRecipientIdentifier.For(address).Value).Select(address => address.Value));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (requested is RequestedErasure).ShouldBeTrue();
        store.ErasureSteps.ShouldBe(["hold person", "find pending", $"hold addresses {held}", "load"]);
    }

    [Fact]
    public async Task A_pending_answer_releases_the_holds_at_once()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pending = StoredErasure(person, Support, Start.AddMinutes(-5));

        var requested = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        requested.ShouldSucceed().ShouldBe(new RequestedErasure(pending.Id, ErasureRequestOutcome.FoundPending));
        store.Rollbacks.ShouldBe(1, "the pending answer ends the transaction that holds the person at once (#513)");
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task The_last_manager_refusal_releases_the_holds_at_once()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        TestPharmacies.Register(person, "Einzige-Leitung-Apotheke").Stored(store);

        var refused = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-refused-last-manager");
        store.Rollbacks.ShouldBe(
            1,
            "the refusal ends the transaction that holds the person and their addresses at once (#513)");
        store.Commits.ShouldBe(0);
    }

    // #513's review: a hold waited for past the lock timeout is the lost race the save would answer, not a 500.
    [Fact]
    public async Task A_hold_past_the_lock_timeout_answers_concurrent_save_and_releases_at_once()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var membership = TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.Stored(store);
        store.HoldsTimeOut = true;

        var refused = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("an erasure whose hold timed out was requested");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        pharmacy.Membership(membership).Status.ShouldBe(MembershipStatus.Active);
        store.StoredErasures.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the timed-out hold ends its transaction at once");
    }

    // #538's review: TryCommitAsync only answers the lost race; the handler ends the transaction that holds the person.
    [Fact]
    public async Task A_lost_race_after_the_holds_rolls_back_at_once()
    {
        var person = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, person, MembershipRole.Employee);
        pharmacy.Stored(store);
        store.LoseNextCommit();

        var lost = await Handler().HandleAsync(
            new RequestErasure(person, Support),
            TestContext.Current.CancellationToken);

        lost.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        store.Rollbacks.ShouldBe(1, "the lost race left the holds to the end of the scope");
    }

    /// <summary>Invites the address and lets the person accept with it, so they are an active member holding that address.</summary>
    private static MembershipIdentifier AcceptAs(
        Pharmacy pharmacy,
        PersonIdentifier person,
        EmailAddress address)
    {
        var token = InvitationToken.From(RandomNumberGenerator.GetHexString(64));
        var membership = MembershipIdentifier.New();
        (pharmacy.Invite(
            membership,
            address,
            JobFunction.Pta,
            MembershipRole.Employee,
            TestPharmacies.RegisteredAt,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(membership, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        (pharmacy.AcceptInvitation(
            token,
            person,
            DisplayName.From("Erika Erased"),
            address,
            TestPharmacies.RegisteredAt) is Unit).ShouldBeTrue();
        return membership;
    }

    private RequestErasureHandler Handler(ErasureAlertSettings? settings = null) => new(
        store,
        store,
        store,
        time,
        settings ?? ErasureAlertSettings.Default,
        NullLogger<RequestErasureHandler>.Instance);

    /// <summary>An erasure in the log, pending (its confirmation not handled yet) unless the test handles it.</summary>
    private Erasure StoredErasure(
        PersonIdentifier person,
        PersonIdentifier by,
        DateTimeOffset requestedAt)
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), person, by, Timestamp.From(requestedAt));
        store.StoredErasures.Add(erasure);
        return erasure;
    }

    /// <summary>So many erasures of other persons requested by the actor at the instant.</summary>
    private void ErasuresBy(
        PersonIdentifier by,
        int count,
        DateTimeOffset requestedAt)
    {
        for (var index = 0; index < count; index++)
        {
            StoredErasure(PersonIdentifier.From(Guid.CreateVersion7()), by, requestedAt);
        }
    }
}
