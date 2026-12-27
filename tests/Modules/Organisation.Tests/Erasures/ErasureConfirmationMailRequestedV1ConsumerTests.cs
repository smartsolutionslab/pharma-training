using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NSubstitute.ExceptionExtensions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.InvitationSenders;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.InvitationRecipients;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// The confirmation mail of an erasure (#115) goes to each of the person's addresses once, before Organisation forgets
/// them; then their names and addresses, invitation recipients and sender are gone, and the erasure is announced with
/// Organisation's step done, in one commit. A redelivery mails nothing again, and a failed send forgets nothing.
/// Slice 6: the same commit requests the deletion of the person's Keycloak account, and a person Organisation holds no
/// address for is confirmed at the account's address where Keycloak verified it (Q5). It forgets only in the pharmacies
/// where the person is or was a member, and never touches another person's membership (#513).
/// </summary>
public class ErasureConfirmationMailRequestedV1ConsumerTests
{
    private static readonly PersonId Owner = PersonId.From(Guid.CreateVersion7());
    private static readonly PersonId Support = PersonId.From(Guid.CreateVersion7());
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryPharmacyStore store = new();
    private readonly IMailSender mails = Substitute.For<IMailSender>();
    private readonly IAccounts accounts = Substitute.For<IAccounts>();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeLogger<ErasureConfirmationMailRequestedV1Consumer> logger = new();
    private readonly List<OutgoingMail> sent = [];
    private readonly List<IReadOnlyList<EmailAddress?>> addressesAtSend = [];
    private readonly PersonId person = PersonId.From(Guid.CreateVersion7());

    public ErasureConfirmationMailRequestedV1ConsumerTests()
    {
        mails.SendAsync(Arg.Do<OutgoingMail>(mail =>
        {
            sent.Add(mail);
            addressesAtSend.Add([.. store.Stored.SelectMany(pharmacy => pharmacy.Memberships).Where(m => m.Person() == person).Select(m => m.Email())]);
        }), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        accounts.FindAsync(Arg.Any<PersonId>(), Arg.Any<CancellationToken>()).Returns((Account?)null);
    }

    [Fact]
    public async Task Each_address_is_mailed_once_then_name_and_address_are_forgotten()
    {
        var setup = ReleasedPersonWithTwoAddresses();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        sent.Select(mail => mail.To).ShouldBe([setup.First.Value, setup.Second.Value], ignoreOrder: true);
        sent.ShouldAllBe(mail => mail.Subject == "Löschung Ihrer Daten bei PharmaTraining");
        addressesAtSend.ShouldAllBe(
            addresses => addresses.All(address => address != null),
            "an address was forgotten before its mail was sent");
        foreach (var membership in store.Stored.SelectMany(pharmacy => pharmacy.Memberships).Where(m => m.Person() == person))
        {
            membership.Ended().Name.ShouldBeNull();
            membership.Ended().Email.ShouldBeNull();
        }

        var revoked = setup.Elsewhere.Membership(setup.RevokedInvitation);
        revoked.Status.ShouldBe(MembershipStatus.Revoked);
        revoked.Revoked().Email.ShouldBeNull();
        setup.Home.Membership(TestPharmacies.FounderOf(setup.Home)).Active().Name.ShouldBe(DisplayName.From("Olaf Owner"));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task The_erasure_is_announced_with_the_organisation_step_done()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        time.Advance(TimeSpan.FromMinutes(2));

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        store.Published.ShouldBe(Announced(setup.Erasure), ignoreOrder: true);
        setup.Erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Mailed);
        setup.Erasure.Handled().HandledAt.ShouldBe(Timestamp.From(Start.AddMinutes(2)));
        var step = setup.Erasure.Steps.ShouldHaveSingleItem();
        step.Module.ShouldBe(ErasureModule.Organisation);
        step.CompletedAt.ShouldBe(Timestamp.From(Start.AddMinutes(2)));
    }

    [Fact]
    public async Task A_redelivery_sends_nothing_and_changes_nothing()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        var message = new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value);
        await Consumer().HandleAsync(message, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromHours(1));

        await Consumer().HandleAsync(message, TestContext.Current.CancellationToken);

        sent.Count.ShouldBe(2);
        store.Published.OfType<PersonErasureRequestedV1>().ShouldHaveSingleItem();
        store.Published.OfType<AccountDeletionRequestedV1>().ShouldHaveSingleItem();
        store.Commits.ShouldBe(1);
        setup.Erasure.Handled().HandledAt.ShouldBe(Timestamp.From(Start));
        setup.Erasure.Steps.ShouldHaveSingleItem().CompletedAt.ShouldBe(Timestamp.From(Start));
    }

    [Fact]
    public async Task A_person_without_an_address_gets_no_mail_and_is_still_announced()
    {
        var erasure = StoredErasure();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        sent.ShouldBeEmpty();
        await mails.DidNotReceiveWithAnyArgs().SendAsync(default!, TestContext.Current.CancellationToken);
        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.NoAddress);
        erasure.Handled().HandledAt.ShouldBe(Timestamp.From(Start));
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_send_forgets_nothing_and_rethrows()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        mails.SendAsync(
            Arg.Any<OutgoingMail>(),
            Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("The SMTP server is gone."));

        await Should.ThrowAsync<IOException>(
            () => Consumer().HandleAsync(
                new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
                TestContext.Current.CancellationToken));

        setup.Home.Membership(setup.HomeMembership).Ended().Name.ShouldBe(DisplayName.From("Erika Erased"));
        setup.Home.Membership(setup.HomeMembership).Ended().Email.ShouldBe(setup.First);
        setup.Elsewhere.Membership(setup.RevokedInvitation).Revoked().Email.ShouldBe(setup.First);
        store.StoredRecipients.Select(recipient => recipient.Id).ShouldContain(InvitationRecipientId.For(setup.First));
        store.StoredSenders.Select(sender => sender.Id).ShouldContain(person);
        setup.Erasure.Confirmation().ShouldBe(ErasureConfirmation.Pending);
        setup.Erasure.Steps.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task An_address_the_server_refuses_for_good_is_given_up_and_the_erasure_goes_on()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        mails.SendAsync(Arg.Is<OutgoingMail>(mail => mail.To == setup.Second.Value), Arg.Any<CancellationToken>())
            .ThrowsAsync(RecipientRefused());

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await mails.Received(1).SendAsync(
            Arg.Is<OutgoingMail>(mail => mail.To == setup.First.Value),
            Arg.Any<CancellationToken>());
        foreach (var membership in store.Stored.SelectMany(pharmacy => pharmacy.Memberships).Where(m => m.Person() == person))
        {
            membership.Ended().Name.ShouldBeNull();
            membership.Ended().Email.ShouldBeNull();
        }

        setup.Elsewhere.Membership(setup.RevokedInvitation).Revoked().Email.ShouldBeNull();
        store.StoredRecipients.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
        setup.Erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Mailed, "one address was mailed");
        setup.Erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(setup.Erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_person_whose_every_address_is_refused_for_good_is_still_forgotten_and_announced()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(RecipientRefused());

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        setup.Home.Membership(setup.HomeMembership).Ended().Name.ShouldBeNull();
        setup.Home.Membership(setup.HomeMembership).Ended().Email.ShouldBeNull();
        setup.Erasure.Handled().Outcome.ShouldBe(
            ErasureConfirmation.Refused,
            "Organisation held addresses, and the server refused every one for good");
        setup.Erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(setup.Erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task A_refusal_that_is_not_a_refused_recipient_forgets_nothing_and_rethrows()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        var refused = new MailNotSentException(
            "The SMTP server refused the mail at MessageNotAccepted with 554 TransactionFailed.",
            mayHaveBeenDelivered: false);
        mails.SendAsync(
            Arg.Is<OutgoingMail>(mail => mail.To == setup.Second.Value),
            Arg.Any<CancellationToken>()).ThrowsAsync(refused);

        var thrown = await Should.ThrowAsync<MailNotSentException>(
            () => Consumer().HandleAsync(
                new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
                TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(refused);
        setup.Home.Membership(setup.HomeMembership).Ended().Name.ShouldBe(DisplayName.From("Erika Erased"));
        setup.Erasure.Confirmation().ShouldBe(ErasureConfirmation.Pending);
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task Recipients_and_the_sender_are_removed()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        var unrelatedRecipient = StoredRecipients.MailedAt(
            EmailAddress.From("unrelated@example.org"),
            Timestamp.From(Start));
        var unrelatedSender = InvitationSender.FirstMailed(Owner, Timestamp.From(Start));
        store.StoredRecipients.Add(unrelatedRecipient);
        store.StoredSenders.Add(unrelatedSender);

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        store.StoredRecipients.ShouldBe([unrelatedRecipient]);
        store.StoredSenders.ShouldBe([unrelatedSender]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_account_deletion_is_requested_in_the_same_commit(bool organisationHoldsAnAddress)
    {
        var erasure = organisationHoldsAnAddress ? ReleasedPersonWithTwoAddresses().Erasure : StoredErasure();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1, "the account's deletion is requested in the commit that announces the erasure");
    }

    [Fact]
    public async Task Without_an_address_in_organisation_the_accounts_verified_address_is_mailed()
    {
        var erasure = StoredErasure();
        var address = EmailAddress.From($"account-{person.Value:N}@example.org");
        var account = new Account(
            address,
            IsServiceAccount: false,
            HoldsStaffRole: false);
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns(account);

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        var mail = sent.ShouldHaveSingleItem();
        mail.To.ShouldBe(address.Value);
        mail.Subject.ShouldBe(ErasureConfirmationMails.Subject);
        erasure.Handled().Outcome.ShouldBe(
            ErasureConfirmation.Mailed,
            "the account's verified address took the confirmation");
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    /// <summary>Keycloak has no account, or an account whose address it did not verify (read as none, docs/adr/0014): nothing is mailed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unverified_missing_or_absent_account_address_is_not_mailed(bool accountExists)
    {
        var erasure = StoredErasure();
        if (accountExists)
        {
            var account = new Account(
                null,
                IsServiceAccount: false,
                HoldsStaffRole: false);
            accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns(account);
        }

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await accounts.Received(1).FindAsync(person, Arg.Any<CancellationToken>());
        sent.ShouldBeEmpty();
        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.NoAddress);
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task With_an_address_in_organisation_keycloak_is_not_asked()
    {
        var setup = ReleasedPersonWithTwoAddresses();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await accounts.DidNotReceiveWithAnyArgs().FindAsync(default!, TestContext.Current.CancellationToken);
        sent.Select(mail => mail.To).ShouldBe([setup.First.Value, setup.Second.Value], ignoreOrder: true);
        store.Published.ShouldBe(Announced(setup.Erasure), ignoreOrder: true);
    }

    /// <summary>
    /// A failed read of the account (Q5) reads as no account address: the erasure must not stop for an address it may
    /// not need. Nothing is mailed, the person is forgotten and both events are committed; the account's deletion then
    /// retries Keycloak on its own. The warning names the erasure alone.
    /// </summary>
    /// <summary>
    /// Keycloak answering with an error, or not reachable at all once the pipeline's retries are spent, reads as no account
    /// address: the erasure goes on, and the account's deletion retries Keycloak on its own.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_account_read_mails_nothing_and_the_erasure_goes_on(bool connectionRefused)
    {
        var erasure = StoredErasure();
        store.StoredSenders.Add(InvitationSender.FirstMailed(person, TestPharmacies.RegisteredAt));
        Exception failure = connectionRefused
            ? new HttpRequestException("Connection refused (keycloak:8080)")
            : new AccountsUnavailableException("Keycloak answered the read with 503.");
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        sent.ShouldBeEmpty();
        store.StoredSenders.ShouldBeEmpty();
        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.NoAddress);
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
        var warning = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain(erasure.Id.Value.ToString());
        warning.Message.ShouldNotContain(person.Value.ToString());
        warning.Message.ShouldNotContain("@");
    }

    [Fact]
    public async Task An_account_address_refused_for_good_is_given_up()
    {
        var erasure = StoredErasure();
        var address = EmailAddress.From($"account-{person.Value:N}@example.org");
        var account = new Account(
            address,
            IsServiceAccount: false,
            HoldsStaffRole: false);
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns(account);
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(RecipientRefused());

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await mails.Received(1).SendAsync(
            Arg.Is<OutgoingMail>(mail => mail.To == address.Value),
            Arg.Any<CancellationToken>());
        erasure.Handled().Outcome.ShouldBe(
            ErasureConfirmation.Refused,
            "the account's address refused the mail for good");
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(ErasureModule.Organisation);
        store.Published.ShouldBe(Announced(erasure), ignoreOrder: true);
        store.Commits.ShouldBe(1);
    }

    /// <summary>#512: addresses were held and every one refused for good; support must not read that as no address held.</summary>
    [Fact]
    public async Task Every_address_refused_for_good_records_the_confirmation_as_refused()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(RecipientRefused());

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await mails.Received(2).SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>());
        setup.Erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Refused);
        setup.Erasure.Handled().HandledAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    /// <summary>#512, Q5: Organisation holds no address, and the account's verified address is refused for good.</summary>
    [Fact]
    public async Task An_account_address_refused_for_good_records_the_confirmation_as_refused()
    {
        var erasure = StoredErasure();
        var address = EmailAddress.From($"account-{person.Value:N}@example.org");
        var account = new Account(
            address,
            IsServiceAccount: false,
            HoldsStaffRole: false);
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns(account);
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(RecipientRefused());

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        await mails.Received(1).SendAsync(
            Arg.Is<OutgoingMail>(mail => mail.To == address.Value),
            Arg.Any<CancellationToken>());
        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Refused);
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task An_unknown_erasure_is_dropped()
    {
        var setup = ReleasedPersonWithTwoAddresses();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(Guid.CreateVersion7(), person.Value),
            TestContext.Current.CancellationToken);

        sent.ShouldBeEmpty();
        setup.Home.Membership(setup.HomeMembership).Ended().Name.ShouldBe(DisplayName.From("Erika Erased"));
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        logger.Collector.Count.ShouldBeGreaterThan(0, "a dropped message is logged");
    }

    /// <summary>#514: the commit that records the confirmation forgets the person's id on the erasure, whatever became of the mail.</summary>
    [Theory]
    [InlineData(ErasureConfirmation.Mailed)]
    [InlineData(ErasureConfirmation.NoAddress)]
    [InlineData(ErasureConfirmation.Refused)]
    public async Task Handling_the_confirmation_records_it_and_keeps_the_person(ErasureConfirmation outcome)
    {
        Erasure erasure;
        if (outcome == ErasureConfirmation.NoAddress)
        {
            erasure = StoredErasure();
        }
        else
        {
            erasure = ReleasedPersonWithTwoAddresses().Erasure;
        }

        if (outcome == ErasureConfirmation.Refused)
        {
            mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(RecipientRefused());
        }

        erasure.Pending().Person.ShouldBe(
            person,
            "the pending erasure holds its person until the confirmation is handled");

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        erasure.Handled().Outcome.ShouldBe(outcome);
        erasure.Pending().Person.ShouldBe(
            person,
            "the erasure holds its person until the account's step completes (#539)");
        store.Commits.ShouldBe(1);
    }

    /// <summary>#514: a confirmation that failed to send forgets nothing, so the erasure stays pending and is found by a second request.</summary>
    [Fact]
    public async Task A_failed_send_keeps_the_erasure_pending_with_its_person()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        mails.SendAsync(
            Arg.Any<OutgoingMail>(),
            Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("The SMTP server is gone."));

        await Should.ThrowAsync<IOException>(
            () => Consumer().HandleAsync(
                new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
                TestContext.Current.CancellationToken));

        setup.Erasure.Pending().Person.ShouldBe(person);
    }

    /// <summary>
    /// #513, owner decision A: an invitation to one of the person's addresses in a pharmacy they never belonged to is not
    /// theirs (a shared mailbox): its address stays, open or revoked, and an open one is not reported as skipped.
    /// </summary>
    [Fact]
    public async Task A_pharmacy_the_person_never_belonged_to_keeps_its_invitation_to_their_address()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        var stranger = TestPharmacies.Register(Owner, "Rosen-Apotheke");
        var revoked = TestPharmacies.Invite(stranger, setup.First.Value);
        (stranger.RevokeInvitation(revoked) is Unit).ShouldBeTrue();
        var open = TestPharmacies.Invite(stranger, setup.Second.Value);
        stranger.Stored(store);

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        stranger.Membership(revoked).Revoked().Email.ShouldBe(
            setup.First,
            "the person never belonged to this pharmacy, so its revoked invitation is not theirs to forget");
        stranger.Membership(open).Status.ShouldBe(MembershipStatus.Invited);
        stranger.Membership(open).Invited().Email.ShouldBe(setup.Second);
        logger.Collector.GetSnapshot().ShouldNotContain(
            record => record.Message.Contains("invited or active again", StringComparison.Ordinal),
            "an invitation in a pharmacy the person never belonged to is not theirs, so it is not skipped either");
        store.Commits.ShouldBe(1);
    }

    /// <summary>#513: another person's membership is never touched, even one holding one of the addresses in the person's own pharmacy.</summary>
    [Fact]
    public async Task Another_persons_membership_holding_the_address_keeps_it()
    {
        var setup = ReleasedPersonWithTwoAddresses();
        var other = PersonId.From(Guid.CreateVersion7());
        var othersMembership = AcceptAs(setup.Home, other, setup.First, "Quentin Other");
        (setup.Home.EndMembership(othersMembership, TestPharmacies.RegisteredAt.PlusDays(2)) is Unit).ShouldBeTrue();
        setup.Home.ClearDomainEvents();

        await Consumer().HandleAsync(
            new ErasureConfirmationMailRequestedV1(setup.Erasure.Id.Value, person.Value),
            TestContext.Current.CancellationToken);

        var others = setup.Home.Membership(othersMembership);
        others.Ended().Person.ShouldBe(other);
        others.Ended().Name.ShouldBe(DisplayName.From("Quentin Other"));
        others.Ended().Email.ShouldBe(
            setup.First,
            "another person's membership is never touched, even one holding the same address");
        setup.Home.Membership(setup.HomeMembership).Ended().Email.ShouldBeNull();
        store.Commits.ShouldBe(1);
    }

    /// <summary>What the mail sender throws when the server refuses the recipient for good (550 5.1.1 on RCPT TO).</summary>
    private static MailNotSentException RecipientRefused() =>
        new(
            "The SMTP server refused the mail at RecipientNotAccepted with 550 MailboxUnavailable.",
            mayHaveBeenDelivered: false,
            recipientRefused: true);

    private ErasureConfirmationMailRequestedV1Consumer Consumer() => new(
        store,
        store,
        store,
        store,
        store,
        mails,
        accounts,
        time,
        logger);

    /// <summary>What the consumer publishes once it forgot the person: the erasure to every service, and the account's deletion to itself.</summary>
    private List<IntegrationEvent> Announced(Erasure erasure) =>
        [new PersonErasureRequestedV1(
            erasure.Id.Value,
            person.Value), new AccountDeletionRequestedV1(erasure.Id.Value, person.Value)];

    private Erasure StoredErasure()
    {
        var erasure = Erasure.Request(ErasureId.New(), person, Support, Timestamp.From(Start));
        store.StoredErasures.Add(erasure);
        return erasure;
    }

    /// <summary>
    /// The state the request leaves: the person's two memberships, under two addresses, ended; an invitation to the first
    /// address revoked in a second pharmacy; a recipient row per address and the person's sender row; the erasure logged.
    /// </summary>
    private Released ReleasedPersonWithTwoAddresses()
    {
        var home = TestPharmacies.Register(Owner, "Stadt-Apotheke");
        var homeMembership = TestPharmacies.AddMember(home, person, MembershipRole.Employee, name: "Erika Erased");
        var first = home.Membership(homeMembership).Active().Email;
        (home.EndMembership(homeMembership, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        home.Stored(store);

        var elsewhere = TestPharmacies.Register(Owner, "Markt-Apotheke");
        var second = EmailAddress.From($"erika-{person.Value:N}@example.net");
        var secondMembership = AcceptAs(elsewhere, person, second, "Erika Erased");
        (elsewhere.EndMembership(secondMembership, TestPharmacies.RegisteredAt.PlusDays(1)) is Unit).ShouldBeTrue();
        var revokedInvitation = TestPharmacies.Invite(elsewhere, first.Value);
        (elsewhere.RevokeInvitation(revokedInvitation) is Unit).ShouldBeTrue();
        elsewhere.Stored(store);

        store.StoredRecipients.Add(StoredRecipients.MailedAt(first, TestPharmacies.RegisteredAt));
        store.StoredRecipients.Add(StoredRecipients.MailedAt(second, TestPharmacies.RegisteredAt));
        store.StoredSenders.Add(InvitationSender.FirstMailed(person, TestPharmacies.RegisteredAt));

        return new Released(StoredErasure(), home, homeMembership, elsewhere, revokedInvitation, first, second);
    }

    private static MembershipId AcceptAs(
        Pharmacy pharmacy,
        PersonId person,
        EmailAddress address,
        string name)
    {
        var token = InvitationToken.From(RandomNumberGenerator.GetHexString(64));
        var membership = MembershipId.New();
        (pharmacy.Invite(
            membership,
            address,
            JobFunction.Pta,
            MembershipRole.Employee,
            TestPharmacies.RegisteredAt,
            InvitationMailLimits.Default) is MembershipId).ShouldBeTrue();
        (pharmacy.IssueInvitationLink(membership, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        (pharmacy.AcceptInvitation(
            token,
            person,
            DisplayName.From(name),
            address,
            TestPharmacies.RegisteredAt) is Unit).ShouldBeTrue();
        return membership;
    }

    private sealed record Released(
        Erasure Erasure,
        Pharmacy Home,
        MembershipId HomeMembership,
        Pharmacy Elsewhere,
        MembershipId RevokedInvitation,
        EmailAddress First,
        EmailAddress Second);
}
