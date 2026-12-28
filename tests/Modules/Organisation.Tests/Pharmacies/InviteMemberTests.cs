using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.InviteMember;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies.Events;

using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.InvitationRecipients;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>A manager invites an address; the invitation keeps only its token's hash and is refused without a manager's say.</summary>
public class InviteMemberTests
{
    private static readonly DateTimeOffset Start = new(2027, 4, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Ben = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly EmailAddress Invitee = EmailAddress.From("invitee@example.org");

    [Fact]
    public async Task A_manager_invites_an_address_and_the_invitation_is_committed()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var time = new FakeTimeProvider(Start);
        time.Advance(TimeSpan.FromMinutes(5));

        var invited = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            NullLogger<InviteMemberHandler>.Instance)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pka, MembershipRole.Manager),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        var membership = pharmacy.Memberships.SingleOrDefault(candidate => candidate.Id == invited.ShouldSucceed());
        membership.ShouldNotBeNull($"no membership {invited.ShouldSucceed()} was stored");
        membership.Status.ShouldBe(MembershipStatus.Invited);
        membership.Invited().Email.ShouldBe(Invitee);
        membership.JobFunction.ShouldBe(JobFunction.Pka);
        membership.Role.ShouldBe(MembershipRole.Manager);
        membership.Invited().ExpiresAt.ShouldBe(Timestamp.From(Start.AddMinutes(5).AddDays(14)));
        var raised = pharmacy.DomainEvents.OfType<MemberInvited>().ShouldHaveSingleItem();
        raised.Membership.ShouldBe(membership.Id);
        raised.ExpiresAt.ShouldBe(Timestamp.From(Start.AddMinutes(5).AddDays(14)));
        membership.InvitationLinks.ShouldBeEmpty();
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task An_invitation_requests_its_mail_in_its_own_commit()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);

        var invited = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        var requested = store.Published.ShouldHaveSingleItem().ShouldBeOfType<InvitationMailRequestedV1>();
        requested.MembershipId.ShouldBe(invited.ShouldSucceed().Value);
        requested.PharmacyId.ShouldBe(pharmacy.Id.Value);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_request_that_goes_away_as_its_commit_completes_still_has_its_mail_requested()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        using var request = new CancellationTokenSource();
        store.OnCommit(request.Cancel);

        var invited = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            request.Token);

        request.IsCancellationRequested.ShouldBeTrue();
        (invited is MembershipIdentifier).ShouldBeTrue();
        store.Published.ShouldHaveSingleItem().ShouldBeOfType<InvitationMailRequestedV1>().MembershipId.ShouldBe(invited.ShouldSucceed().Value);
    }

    [Fact]
    public async Task An_invitation_is_stored_without_a_link_until_its_mail_issues_one()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);

        var invited = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        pharmacy.Membership(invited.ShouldSucceed()).InvitationLinks.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_employee_may_not_invite()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        pharmacy.Stored(store);

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Anna, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("an employee's invitation was accepted");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.capability-missing");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        pharmacy.Memberships.ShouldNotContain(membership => membership.Email() == Invitee);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_stranger_and_an_unknown_pharmacy_are_not_found()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var handler = Handler(store);

        var stranger = await handler.HandleAsync(
            new InviteMember(pharmacy.Id, Ben, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        var unknown = await handler.HandleAsync(
            new InviteMember(PharmacyIdentifier.New(), Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (stranger is ApiError).ShouldBeTrue("a stranger's invitation was accepted");
        stranger.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        stranger.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        (unknown is ApiError).ShouldBeTrue("an invitation to an unknown pharmacy was accepted");
        unknown.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        unknown.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        pharmacy.Memberships.ShouldNotContain(membership => membership.Email() == Invitee);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task An_address_that_is_invited_or_active_is_refused_as_a_conflict()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.Invite(pharmacy, "invited@example.org");
        pharmacy.Stored(store);
        var founder = pharmacy.Membership(TestPharmacies.FounderOf(pharmacy)).Active().Email;
        var handler = Handler(store);
        List<EmailAddress> taken = [EmailAddress.From("Invited@Example.org"), founder];

        foreach (var address in taken)
        {
            var refused = await handler.HandleAsync(
                new InviteMember(pharmacy.Id, Owner, address, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

            (refused is ApiError).ShouldBeTrue($"{address} was invited again");
            refused.ShouldBeRefused().Code.ShouldBe("organisation.already-member-or-invited");
            refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        }

        pharmacy.Memberships.Count.ShouldBe(2);
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task An_invitation_that_lost_the_race_is_told_the_pharmacy_changed()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.LoseNextCommit();

        var lost = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (lost is ApiError).ShouldBeTrue("the lost commit was answered as a success");
        lost.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-changed");
        lost.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_invite_at_the_daily_cap_answers_429_too_many_invitations_today_and_commits_and_publishes_nothing()
    {
        var store = new InMemoryPharmacyStore();
        var capOfOne = new InvitationMailLimits(RenewCooldown.From(TimeSpan.FromMinutes(10)), DailyMailCap.From(1));
        var pharmacy = TestPharmacies.Register(Owner);
        (pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("first@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            Timestamp.From(Start),
            capOfOne) is MembershipIdentifier).ShouldBeTrue();
        pharmacy.Stored(store);
        var memberships = pharmacy.Memberships.Count;
        var time = new FakeTimeProvider(Start);
        time.Advance(TimeSpan.FromHours(1));

        var refused = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            capOfOne,
            RecipientAndSenderMailLimits.Default,
            NullLogger<InviteMemberHandler>.Instance)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("a second invitation mail was requested on a day capped at one");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.too-many-invitations-today");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.TooManyRequests);
        var expected = new DateTimeOffset(
            2027,
            4,
            2,
            0,
            0,
            0,
            TimeSpan.Zero);
        refused.ShouldBeRefused().ShouldBeOfType<RetryLaterFailure>().RetryAt.ShouldBe(expected);
        pharmacy.Memberships.Count.ShouldBe(memberships);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_mail_day_beyond_tomorrow_is_logged_as_a_warning_naming_the_pharmacy_and_both_days()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        (pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ahead@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            Timestamp.From(Start.AddDays(3)),
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        pharmacy.Stored(store);
        var logger = new FakeLogger<InviteMemberHandler>();

        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        var invited = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            fakeDatabaseClock,
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            logger)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        var warning = logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Warning).ShouldHaveSingleItem();
        warning.Message.ShouldContain(pharmacy.Id.Value.ToString());
        warning.Message.ShouldContain("2027-04-04");
        warning.Message.ShouldContain("2027-04-01");
        warning.Message.ShouldContain("the database's clock moved back");
    }

    [Fact]
    public async Task A_stored_mail_day_of_tomorrow_is_no_clock_fault_and_logs_no_warning()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        (pharmacy.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("ahead@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            Timestamp.From(Start.AddDays(1)),
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        pharmacy.Stored(store);
        var logger = new FakeLogger<InviteMemberHandler>();

        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        var invited = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            fakeDatabaseClock,
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            logger)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Warning).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_invitation_is_counted_and_dated_on_the_database_clock_not_the_host_clock()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        await using var services = new ServiceCollection()
            .AddSingleton<IPharmacyStore>(store)
            .AddSingleton<IInvitationRecipientStore>(store)
            .AddSingleton<IInvitationSenderStore>(store)
            .AddSingleton<IErasureStore>(store)
            .AddSingleton<IOrganisationUnitOfWork>(store)
            .AddSingleton<TimeProvider>(new FakeTimeProvider(Start.AddDays(3)))
            .AddSingleton<IDatabaseClock>(fakeDatabaseClock)
            .AddSingleton(InvitationMailLimits.Default)
            .AddSingleton(RecipientAndSenderMailLimits.Default)
            .AddLogging()
            .BuildServiceProvider();

        var invited = await ActivatorUtilities.CreateInstance<InviteMemberHandler>(services)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        pharmacy.InvitationMailDay.ShouldBe(
            UtcDay.Of(Timestamp.From(Start)),
            "the mail was counted on the host's day, three days ahead of the database's");
        var membership = pharmacy.Memberships.Single(candidate => candidate.Id == invited.ShouldSucceed());
        membership.Invited().RequestedAt.ShouldBe(Timestamp.From(Start));
        membership.Invited().ExpiresAt.ShouldBe(Timestamp.From(Start.AddDays(14)));
    }

    // #265: each invite counts on its address (one mail per address per cooldown, across pharmacies) and on its
    // sender (so many a UTC day, across pharmacies). A refusal commits and publishes nothing.
    [Fact]
    public async Task An_invite_counts_the_address_and_the_sender_in_its_commit()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);

        var inviteMember = new InviteMember(
            pharmacy.Id,
            Owner,
            EmailAddress.From(" Invitee@Example.org "),
            JobFunction.Pta,
            MembershipRole.Employee);
        var invited = await Handler(store).HandleAsync(inviteMember, TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        store.Commits.ShouldBe(1);
        var recipient = store.StoredRecipients.ShouldHaveSingleItem("the invite stored no recipient");
        recipient.Id.ShouldBe(InvitationRecipientIdentifier.For(Invitee));
        recipient.LastMailedAt.ShouldBe(Timestamp.From(Start));
        var sender = store.StoredSenders.ShouldHaveSingleItem("the invite stored no sender");
        sender.Id.ShouldBe(Owner);
        sender.MailDay.ShouldBe(UtcDay.Of(Timestamp.From(Start)));
        sender.MailsThatDay.Value.ShouldBe(1);
    }

    [Fact]
    public async Task An_invite_of_an_address_mailed_within_the_cooldown_from_another_pharmacy_answers_429_recipient_mailed_recently_and_commits_and_publishes_nothing()
    {
        var store = new InMemoryPharmacyStore();
        var other = TestPharmacies.Register(Ben, "Rosen-Apotheke").Stored(store);
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var time = new FakeTimeProvider(Start);
        ((await Handler(store, time).HandleAsync(
            new InviteMember(other.Id, Ben, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken)) is MembershipIdentifier).ShouldBeTrue();
        time.Advance(TimeSpan.FromMinutes(4));

        var refused = await Handler(store, time).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("an address another pharmacy mailed 4 minutes ago was mailed again");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.recipient-mailed-recently");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.ShouldBeRefused().ShouldBeOfType<RetryLaterFailure>().RetryAt.ShouldBe(Start.AddMinutes(10));
        refused.ShouldBeRefused().Message.ShouldNotContain(other.Id.Value.ToString());
        store.Commits.ShouldBe(1);
        store.Published.ShouldHaveSingleItem();
        store.StoredRecipients.ShouldHaveSingleItem().LastMailedAt.ShouldBe(Timestamp.From(Start));
        store.StoredSenders.ShouldNotContain(sender => sender.Id == Owner, "the refused invite counted on its sender");
    }

    [Fact]
    public async Task A_re_invite_after_a_revoke_within_the_cooldown_answers_429_recipient_mailed_recently()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var time = new FakeTimeProvider(Start);
        var first = await Handler(store, time).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        (first is MembershipIdentifier).ShouldBeTrue();
        (pharmacy.RevokeInvitation(first.ShouldSucceed()) is Unit).ShouldBeTrue();
        pharmacy.ClearDomainEvents();
        time.Advance(TimeSpan.FromMinutes(1));

        var refused = await Handler(store, time).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("a revoke and re-invite mailed the address again a minute later");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.recipient-mailed-recently");
        refused.ShouldBeRefused().ShouldBeOfType<RetryLaterFailure>().RetryAt.ShouldBe(Start.AddMinutes(10));
        store.Commits.ShouldBe(1);
        store.Published.ShouldHaveSingleItem();
        store.StoredRecipients.ShouldHaveSingleItem().LastMailedAt.ShouldBe(
            Timestamp.From(Start),
            "a revoke gave the address's cooldown back");
    }

    [Fact]
    public async Task An_invite_by_a_sender_at_the_daily_cap_answers_429_too_many_invitations_sent_today_and_commits_and_publishes_nothing()
    {
        var store = new InMemoryPharmacyStore();
        var first = TestPharmacies.Register(Owner).Stored(store);
        var second = TestPharmacies.Register(Owner, "Rosen-Apotheke").Stored(store);
        var time = new FakeTimeProvider(Start);
        var capOfOne = new RecipientAndSenderMailLimits(
            RecipientCooldown.From(TimeSpan.FromMinutes(10)),
            DailyMailCap.From(1));
        var inviteMember = new InviteMember(
            first.Id,
            Owner,
            EmailAddress.From("anna@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee);
        var invited = await Handler(store, time, capOfOne).HandleAsync(
            inviteMember,
            TestContext.Current.CancellationToken);
        (invited is MembershipIdentifier).ShouldBeTrue();
        time.Advance(TimeSpan.FromHours(1));

        var refused = await Handler(store, time, capOfOne).HandleAsync(
            new InviteMember(second.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("a sender capped at one mail a day sent a second from another pharmacy");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.too-many-invitations-sent-today");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.TooManyRequests);
        var expected = new DateTimeOffset(
            2027,
            4,
            2,
            0,
            0,
            0,
            TimeSpan.Zero);
        refused.ShouldBeRefused().ShouldBeOfType<RetryLaterFailure>().RetryAt.ShouldBe(expected);
        store.Commits.ShouldBe(1);
        store.Published.ShouldHaveSingleItem();
        store.StoredRecipients.ShouldNotContain(
            recipient => recipient.Id == InvitationRecipientIdentifier.For(Invitee),
            "the refused invite counted on its address");
        store.StoredSenders.ShouldHaveSingleItem().MailsThatDay.Value.ShouldBe(1);
    }

    [Fact]
    public async Task Another_sender_and_another_address_are_not_limited_by_them()
    {
        var store = new InMemoryPharmacyStore();
        var owners = TestPharmacies.Register(Owner).Stored(store);
        var annas = TestPharmacies.Register(Anna, "Rosen-Apotheke").Stored(store);
        var time = new FakeTimeProvider(Start);
        var capOfTwo = new RecipientAndSenderMailLimits(
            RecipientCooldown.From(TimeSpan.FromMinutes(10)),
            DailyMailCap.From(2));
        var handler = Handler(store, time, capOfTwo);

        var invitee = await handler.HandleAsync(
            new InviteMember(owners.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        var inviteMember = new InviteMember(
            owners.Id,
            Owner,
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee);
        var anotherAddress = await handler.HandleAsync(inviteMember, TestContext.Current.CancellationToken);
        var command = new InviteMember(
            annas.Id,
            Anna,
            EmailAddress.From("cleo@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee);
        var anotherSender = await handler.HandleAsync(command, TestContext.Current.CancellationToken);

        (invitee is MembershipIdentifier).ShouldBeTrue();
        (anotherAddress is MembershipIdentifier).ShouldBeTrue("an address was refused because another address was mailed a moment ago");
        (anotherSender is MembershipIdentifier).ShouldBeTrue("a sender was refused because another sender reached the daily cap");
        store.StoredSenders.Where(sender => sender.Id == Owner).ShouldHaveSingleItem("the owner's mails were not counted").MailsThatDay.Value.ShouldBe(2);
        store.StoredSenders.Where(sender => sender.Id == Anna).ShouldHaveSingleItem("Anna's mail was not counted").MailsThatDay.Value.ShouldBe(1);
        store.StoredRecipients.Count.ShouldBe(3);
    }

    [Fact]
    public async Task An_address_already_invited_is_still_a_conflict_within_the_recipient_cooldown()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var time = new FakeTimeProvider(Start);
        ((await Handler(store, time).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken)) is MembershipIdentifier).ShouldBeTrue();
        time.Advance(TimeSpan.FromMinutes(1));

        var refused = await Handler(store, time).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.already-member-or-invited");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task The_pharmacy_cap_is_answered_before_the_recipient_cooldown_and_the_recipient_cooldown_before_the_sender_cap()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacyCapOfOne = new InvitationMailLimits(
            RenewCooldown.From(TimeSpan.FromMinutes(10)),
            DailyMailCap.From(1));
        var senderCapOfOne = new RecipientAndSenderMailLimits(
            RecipientCooldown.From(TimeSpan.FromMinutes(10)),
            DailyMailCap.From(1));
        var full = TestPharmacies.Register(Owner);
        (full.Invite(
            MembershipIdentifier.New(),
            EmailAddress.From("first@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee,
            Timestamp.From(Start),
            pharmacyCapOfOne) is MembershipIdentifier).ShouldBeTrue();
        full.Stored(store);
        var open = TestPharmacies.Register(Owner, "Rosen-Apotheke").Stored(store);
        var another = TestPharmacies.Register(Owner, "Linden-Apotheke").Stored(store);
        store.StoredRecipients.Add(StoredRecipients.MailedAt(Invitee, Timestamp.From(Start)));
        store.StoredSenders.Add(InvitationSender.FirstMailed(Owner, Timestamp.From(Start)));
        var time = new FakeTimeProvider(Start.AddMinutes(1));
        var handler = new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            pharmacyCapOfOne,
            senderCapOfOne,
            NullLogger<InviteMemberHandler>.Instance);

        var pharmacyCap = await handler.HandleAsync(
            new InviteMember(full.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        var recipientCooldown = await handler.HandleAsync(
            new InviteMember(open.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        var inviteMember = new InviteMember(
            another.Id,
            Owner,
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee);
        var senderCap = await handler.HandleAsync(inviteMember, TestContext.Current.CancellationToken);

        (pharmacyCap is ApiError).ShouldBeTrue();
        pharmacyCap.ShouldBeRefused().Code.ShouldBe("organisation.too-many-invitations-today");
        (recipientCooldown is ApiError).ShouldBeTrue();
        recipientCooldown.ShouldBeRefused().Code.ShouldBe("organisation.recipient-mailed-recently");
        (senderCap is ApiError).ShouldBeTrue();
        senderCap.ShouldBeRefused().Code.ShouldBe("organisation.too-many-invitations-sent-today");
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    /// <summary>
    /// A refusal after the count has held the recipient's and the sender's rows rolls their transaction back at once (review
    /// of #395), so a request waiting for one of those rows goes on now rather than when the scope ends.
    /// </summary>
    [Fact]
    public async Task An_invitation_refused_once_its_rows_are_held_rolls_back_at_once()
    {
        var store = new InMemoryPharmacyStore();
        var senderCapOfOne = new RecipientAndSenderMailLimits(
            RecipientCooldown.From(TimeSpan.FromMinutes(10)),
            DailyMailCap.From(1));
        var open = TestPharmacies.Register(Owner).Stored(store);
        store.StoredRecipients.Add(StoredRecipients.MailedAt(Invitee, Timestamp.From(Start)));
        store.StoredSenders.Add(InvitationSender.FirstMailed(Owner, Timestamp.From(Start)));
        var handler = Handler(store, new FakeTimeProvider(Start.AddMinutes(1)), senderCapOfOne);

        var recipientCooldown = await handler.HandleAsync(
            new InviteMember(open.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        var inviteMember = new InviteMember(
            open.Id,
            Owner,
            EmailAddress.From("ben@example.org"),
            JobFunction.Pta,
            MembershipRole.Employee);
        var senderCap = await handler.HandleAsync(inviteMember, TestContext.Current.CancellationToken);

        recipientCooldown.ShouldBeRefused().Code.ShouldBe("organisation.recipient-mailed-recently");
        senderCap.ShouldBeRefused().Code.ShouldBe("organisation.too-many-invitations-sent-today");
        store.Rollbacks.ShouldBe(2, "a refusal left its held rows to the end of the scope");
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task An_invitation_whose_recipient_row_stayed_locked_past_the_lock_timeout_rolls_back_at_once()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.TimeOutNextRecipientLock();

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        store.Rollbacks.ShouldBe(1, "a lock timeout left its transaction to the end of the scope");
    }

    [Fact]
    public async Task An_invitation_that_lost_the_race_stores_neither_its_address_nor_its_sender()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.LoseNextCommit();

        var lost = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        await store.CommitAsync(TestContext.Current.CancellationToken);

        (lost is ApiError).ShouldBeTrue();
        lost.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-changed");
        store.StoredRecipients.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_invitation_whose_recipient_row_stayed_locked_past_the_lock_timeout_is_told_to_try_again_and_commits_nothing()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.TimeOutNextRecipientLock();

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_invitation_whose_sender_row_stayed_locked_past_the_lock_timeout_is_told_to_try_again_and_leaves_no_recipient_behind()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.TimeOutNextSenderLock();

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);
        await store.CommitAsync(TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Published.ShouldBeEmpty();
        store.StoredRecipients.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_sender_mail_day_beyond_tomorrow_is_logged_as_a_warning_and_today_starts_the_tally_afresh()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.StoredSenders.Add(InvitationSender.FirstMailed(Owner, Timestamp.From(Start.AddDays(3))));
        var logger = new FakeLogger<InviteMemberHandler>();

        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        var invited = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            fakeDatabaseClock,
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            logger)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        var warning = logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Warning).ShouldHaveSingleItem("a sender's mail day three days ahead was not logged");
        warning.Message.ShouldContain(Owner.Value.ToString());
        warning.Message.ShouldContain("2027-04-04");
        warning.Message.ShouldContain("2027-04-01");
        warning.Message.ShouldNotContain(Invitee.Value);
        warning.Message.ShouldContain("the database's clock moved back");
        var sender = store.StoredSenders.ShouldHaveSingleItem();
        sender.MailDay.ShouldBe(UtcDay.Of(Timestamp.From(Start)));
        sender.MailsThatDay.Value.ShouldBe(1);
    }

    // #326
    [Theory]
    [InlineData(10, "2027-04-01T08:10:00")]
    [InlineData(60 * 24 * 365, "2028-03-31T08:00:00")]
    public async Task A_stored_recipient_instant_a_cooldown_or_more_ahead_is_logged_as_a_warning_naming_only_the_two_instants(
        int minutesAhead,
        string storedInstant)
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.StoredRecipients.Add(StoredRecipients.MailedAt(Invitee, Timestamp.From(Start.AddMinutes(minutesAhead))));
        var logger = new FakeLogger<InviteMemberHandler>();

        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        var invited = await new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            fakeDatabaseClock,
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            logger)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        var warning = logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Warning)
            .ShouldHaveSingleItem($"a recipient's instant {minutesAhead} minutes ahead was discarded without a warning");
        warning.Message.ShouldContain(storedInstant, Case.Sensitive, "the warning does not name the stored instant");
        warning.Message.ShouldContain(
            "2027-04-01T08:00:00",
            Case.Sensitive,
            "the warning does not name the database's now");
        warning.Message.ShouldContain("the database's clock moved back");
        var recipient = InvitationRecipientIdentifier.For(Invitee).Value;
        warning.Message.ShouldNotContain(Invitee.Value, Case.Insensitive, "the warning names the address");
        warning.Message.ShouldNotContain(
            recipient.ToString("D"),
            Case.Insensitive,
            "the warning names the recipient id");
        warning.Message.ShouldNotContain(
            recipient.ToString("N"),
            Case.Insensitive,
            "the warning names the recipient id");
        foreach (var property in warning.StructuredState ?? [])
        {
            (property.Value ?? string.Empty).ShouldNotContain(
                Invitee.Value,
                Case.Insensitive,
                $"the warning's {property.Key} names the address");
            (property.Value ?? string.Empty).ShouldNotContain(
                recipient.ToString("D"),
                Case.Insensitive,
                $"the warning's {property.Key} names the recipient id");
            (property.Value ?? string.Empty).ShouldNotContain(
                recipient.ToString("N"),
                Case.Insensitive,
                $"the warning's {property.Key} names the recipient id");
        }

        store.StoredRecipients.ShouldHaveSingleItem().LastMailedAt.ShouldBe(Timestamp.From(Start));
    }

    [Fact]
    public async Task The_address_and_the_sender_are_counted_on_the_database_clock_not_the_host_clock()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));
        await using var services = new ServiceCollection()
            .AddSingleton<IPharmacyStore>(store)
            .AddSingleton<IInvitationRecipientStore>(store)
            .AddSingleton<IInvitationSenderStore>(store)
            .AddSingleton<IErasureStore>(store)
            .AddSingleton<IOrganisationUnitOfWork>(store)
            .AddSingleton<TimeProvider>(new FakeTimeProvider(Start.AddDays(3)))
            .AddSingleton<IDatabaseClock>(fakeDatabaseClock)
            .AddSingleton(InvitationMailLimits.Default)
            .AddSingleton(RecipientAndSenderMailLimits.Default)
            .AddLogging()
            .BuildServiceProvider();

        var invited = await ActivatorUtilities.CreateInstance<InviteMemberHandler>(services)
            .HandleAsync(
                new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
                TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        store.StoredRecipients.ShouldHaveSingleItem().LastMailedAt.ShouldBe(
            Timestamp.From(Start),
            "the address was counted on the host's clock");
        store.StoredSenders.ShouldHaveSingleItem().MailDay.ShouldBe(
            UtcDay.Of(Timestamp.From(Start)),
            "the sender was counted on the host's day");
    }

    [Fact]
    public void By_default_an_address_is_mailed_at_most_every_10_minutes_and_a_sender_sends_at_most_100_a_day()
    {
        RecipientAndSenderMailLimits.Default.RecipientCooldown.Value.ShouldBe(TimeSpan.FromMinutes(10));
        RecipientAndSenderMailLimits.Default.MailsPerSenderPerDay.Value.ShouldBe(100);
    }

    // #513, owner decision 2: while a person's erasure is pending, no invitation to their address starts in a pharmacy
    // where they are or were a member; that is exactly where the erasure request revokes its invitations.
    [Fact]
    public async Task Inviting_an_address_whose_erasure_is_pending_is_refused_and_nothing_is_saved_or_counted()
    {
        var store = new InMemoryPharmacyStore();
        var erased = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var former = AcceptAs(pharmacy, erased, Invitee);
        (pharmacy.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        pharmacy.Stored(store);
        PendingErasureOf(store, erased);
        var mailDay = pharmacy.InvitationMailDay;
        var mailsThatDay = pharmacy.InvitationMailsThatDay;

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("an invitation to an address whose erasure is pending was accepted");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-pending");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        pharmacy.Memberships.ShouldNotContain(membership => membership.Status == MembershipStatus.Invited);
        pharmacy.InvitationMailDay.ShouldBe(mailDay);
        pharmacy.InvitationMailsThatDay.ShouldBe(mailsThatDay);
        store.Published.ShouldBeEmpty();
        store.StoredRecipients.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the refusal ends the transaction that holds the address at once");
    }

    [Fact]
    public async Task The_address_is_held_before_its_pending_erasure_is_looked_up()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);

        ((await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken)) is MembershipIdentifier).ShouldBeTrue();

        store.ErasureSteps.ShouldBe([$"hold addresses {Invitee.Value}", "pending address"]);
    }

    /// <summary>Guard: the capability is checked first (ADR 0003), so a caller without it learns nothing about erasures.</summary>
    [Fact]
    public async Task A_caller_without_the_capability_learns_nothing_of_an_erasure()
    {
        var store = new InMemoryPharmacyStore();
        var erased = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        var former = AcceptAs(pharmacy, erased, Invitee);
        (pharmacy.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        pharmacy.Stored(store);
        PendingErasureOf(store, erased);

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Anna, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        refused.ShouldBeRefused().Code.ShouldBe("organisation.capability-missing");
        store.ErasureSteps.ShouldBeEmpty();
    }

    /// <summary>Guard: the refusal mirrors what the erasure revokes, so a pharmacy the erased person never belonged to may invite their address.</summary>
    [Fact]
    public async Task The_address_may_be_invited_in_a_pharmacy_the_erased_person_never_belonged_to()
    {
        var store = new InMemoryPharmacyStore();
        var erased = PersonIdentifier.From(Guid.CreateVersion7());
        var theirs = TestPharmacies.Register(Owner, "Markt-Apotheke");
        AcceptAs(theirs, erased, Invitee);
        theirs.Stored(store);
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        PendingErasureOf(store, erased);

        var invited = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        store.Commits.ShouldBe(1);
    }

    /// <summary>
    /// Guard: once the erasure's step keycloak is recorded it holds no person any more (#539), and the address may be invited
    /// again. (In the database the confirmation has also taken the address off the person's memberships by then.)
    /// </summary>
    [Fact]
    public async Task The_address_may_be_invited_again_once_the_erasure_lets_go_of_the_person()
    {
        var store = new InMemoryPharmacyStore();
        var erased = PersonIdentifier.From(Guid.CreateVersion7());
        var pharmacy = TestPharmacies.Register(Owner);
        var former = AcceptAs(pharmacy, erased, Invitee);
        (pharmacy.EndMembership(former, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        pharmacy.Stored(store);
        var erasure = PendingErasureOf(store, erased);
        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, Timestamp.From(Start));
        erasure.CompleteStep(ErasureModule.Keycloak, Timestamp.From(Start));

        var invited = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (invited is MembershipIdentifier).ShouldBeTrue();
        store.Commits.ShouldBe(1);
    }

    // #513's review: a hold of the address waited for past the lock timeout answers the retryable lost race, not a 500.
    [Fact]
    public async Task An_invitation_whose_hold_times_out_answers_concurrent_save_and_saves_nothing()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.HoldsTimeOut = true;

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("an invitation whose hold timed out was saved");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        pharmacy.Memberships.ShouldNotContain(membership => membership.Status == MembershipStatus.Invited);
        store.ErasureSteps.ShouldBe([$"hold addresses {Invitee.Value}"]);
        store.Published.ShouldBeEmpty();
        store.StoredRecipients.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the timed-out hold ends its transaction at once");
    }

    // #513's review: a refusal of the pharmacy's own, after the address is held, ends the transaction that holds it at once.
    [Fact]
    public async Task A_refusal_by_the_pharmacy_after_the_address_is_held_rolls_back_at_once()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner);
        TestPharmacies.Invite(pharmacy, Invitee.Value);
        pharmacy.Stored(store);

        var refused = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        refused.ShouldBeRefused().Code.ShouldBe("organisation.already-member-or-invited");
        store.Rollbacks.ShouldBe(1, "the refusal left the address's hold to the end of the scope");
        store.Commits.ShouldBe(0);
    }

    // #538's review: TryCommitAsync only answers the lost race; the handler ends the transaction that holds the address.
    [Fact]
    public async Task A_lost_race_after_the_address_is_held_rolls_back_at_once()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = TestPharmacies.Register(Owner).Stored(store);
        store.LoseNextCommit();

        var lost = await Handler(store).HandleAsync(
            new InviteMember(pharmacy.Id, Owner, Invitee, JobFunction.Pta, MembershipRole.Employee),
            TestContext.Current.CancellationToken);

        lost.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-changed");
        store.Rollbacks.ShouldBe(1, "the lost race left the address's hold to the end of the scope");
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

    /// <summary>A pending erasure of the person in the log: its confirmation is not handled yet, so it holds the person.</summary>
    private static Erasure PendingErasureOf(
        InMemoryPharmacyStore store,
        PersonIdentifier person)
    {
        var erasure = Erasure.Request(
            ErasureIdentifier.New(),
            person,
            PersonIdentifier.From(Guid.CreateVersion7()),
            Timestamp.From(Start.AddMinutes(-5)));
        store.StoredErasures.Add(erasure);
        return erasure;
    }

    private static InviteMemberHandler Handler(
        InMemoryPharmacyStore store,
        FakeTimeProvider time,
        RecipientAndSenderMailLimits? recipientAndSender = null) =>
        new(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            InvitationMailLimits.Default,
            recipientAndSender ?? RecipientAndSenderMailLimits.Default,
            NullLogger<InviteMemberHandler>.Instance);

    private static InviteMemberHandler Handler(InMemoryPharmacyStore store)
    {
        var fakeDatabaseClock = new FakeDatabaseClock(new FakeTimeProvider(Start));

        return new(
            store,
            store,
            store,
            store,
            store,
            fakeDatabaseClock,
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            NullLogger<InviteMemberHandler>.Instance);
    }
}
