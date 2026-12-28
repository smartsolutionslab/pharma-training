using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.ChangeMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.EndMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.InviteMember;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RegisterPharmacy;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RenewInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RequestErasure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RevokeInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

/// <summary>
/// What Organisation's log tells an operator afterwards: a pharmacy registered, an invitation made, renewed, revoked or
/// accepted, a membership changed or ended, an erasure requested and each of its steps completed. Each is one entry at
/// Information, with ids, codes and counts only and never a person's id, written once its commit is done; a change that
/// changes nothing, a repeated request or completion, a refusal and a lost race write none.
/// </summary>
public class OrganisationBusinessEventsTests
{
    private const string StepTemplate = "Step {Module} of erasure {Erasure} is completed; {Steps} of its steps are recorded.";

    private static readonly DateTimeOffset Start = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Support = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly EmailAddress AnnaMail = EmailAddress.From("anna@example.org");

    private readonly InMemoryPharmacyStore store = new();
    private readonly IAccounts accounts = Substitute.For<IAccounts>();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeLogCollector log = new();

    public OrganisationBusinessEventsTests()
    {
        accounts.FindAsync(Arg.Any<PersonIdentifier>(), Arg.Any<CancellationToken>()).Returns((Account?)null);
        // As the database's commit does: it dispatches the aggregates' domain events and takes them away.
        store.OnCommit(() => store.Stored.ForEach(pharmacy => pharmacy.ClearDomainEvents()));
    }

    [Fact]
    public async Task A_registered_pharmacy_is_logged()
    {
        await RegisterAsync();

        ShouldTell("Pharmacy {Pharmacy} is registered.", store.Stored.ShouldHaveSingleItem());
    }

    [Fact]
    public async Task An_invited_member_is_logged()
    {
        var pharmacy = Stored();

        var membership = (await InviteAsync(pharmacy)).ShouldSucceed();

        ShouldTell("Membership {Membership} is invited to pharmacy {Pharmacy}.", pharmacy, membership);
    }

    [Fact]
    public async Task A_renewed_invitation_is_logged()
    {
        var pharmacy = Stored();
        var membership = TestPharmacies.Invite(pharmacy, AnnaMail.Value);

        await RenewAsync(pharmacy, membership);

        ShouldTell(
            "The invitation of membership {Membership} to pharmacy {Pharmacy} is renewed.",
            pharmacy,
            membership);
    }

    [Fact]
    public async Task A_revoked_invitation_is_logged()
    {
        var pharmacy = Stored();
        var membership = TestPharmacies.Invite(pharmacy, AnnaMail.Value);

        await RevokeAsync(pharmacy, membership);

        ShouldTell(
            "The invitation of membership {Membership} to pharmacy {Pharmacy} is revoked.",
            pharmacy,
            membership);
    }

    [Fact]
    public async Task An_accepted_invitation_is_logged_with_its_membership()
    {
        var pharmacy = Stored();
        var membership = TestPharmacies.Invite(pharmacy, AnnaMail.Value);

        await AcceptAsync(pharmacy, membership);

        ShouldTell(
            "The invitation of membership {Membership} to pharmacy {Pharmacy} is accepted.",
            pharmacy,
            membership);
    }

    [Fact]
    public async Task A_changed_membership_is_logged_with_its_role_and_a_change_that_changes_nothing_is_not()
    {
        var pharmacy = Stored();
        var membership = TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);
        pharmacy.ClearDomainEvents();

        await ChangeAsync(pharmacy, membership);
        await ChangeAsync(pharmacy, membership);

        ShouldTell(
            "Membership {Membership} of pharmacy {Pharmacy} is changed; its role is {Role}.",
            pharmacy,
            membership)
            .GetStructuredStateValue("Role").ShouldBe(nameof(MembershipRole.Manager));
    }

    [Fact]
    public async Task An_ended_membership_is_logged()
    {
        var pharmacy = Stored();
        var membership = TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee);

        await EndAsync(pharmacy, membership);

        ShouldTell("Membership {Membership} of pharmacy {Pharmacy} is ended.", pharmacy, membership);
    }

    [Fact]
    public async Task A_requested_erasure_is_logged_and_a_request_that_finds_it_pending_is_not()
    {
        await RequestErasureAsync();
        await RequestErasureAsync();

        var entry = OnlyEntry("Erasure {Erasure} is requested.");
        var erasure = store.StoredErasures.ShouldHaveSingleItem();
        entry.GetStructuredStateValue("Erasure").ShouldBe(erasure.Id.Value.ToString());
    }

    [Theory]
    [InlineData("learning")]
    [InlineData("certification")]
    [InlineData("compliance")]
    [InlineData("editorial")]
    [InlineData("organisation")]
    [InlineData("keycloak")]
    public async Task A_completed_step_of_an_erasure_is_logged_once(string module)
    {
        var erasure = StoredErasure();

        await CompleteAsync(erasure, module);
        await CompleteAsync(erasure, module);

        var entry = OnlyEntry(StepTemplate);
        entry.GetStructuredStateValue("Erasure").ShouldBe(erasure.Id.Value.ToString());
        entry.GetStructuredStateValue("Module").ShouldBe(module);
        entry.GetStructuredStateValue("Steps").ShouldBe("1");
    }

    [Fact]
    public async Task The_account_step_support_records_by_hand_is_logged_once()
    {
        var erasure = StoredErasure();
        erasure.CompleteStep(ErasureModule.Organisation, Timestamp.From(Start));

        await RecordAccountDeletedAsync(erasure);
        await RecordAccountDeletedAsync(erasure);

        var entry = OnlyEntry(StepTemplate);
        entry.GetStructuredStateValue("Erasure").ShouldBe(erasure.Id.Value.ToString());
        entry.GetStructuredStateValue("Module").ShouldBe("keycloak");
        entry.GetStructuredStateValue("Steps").ShouldBe("2");
    }

    [Fact]
    public async Task A_change_that_lost_the_race_is_not_logged()
    {
        var pharmacy = Stored();
        var invited = TestPharmacies.Invite(pharmacy, AnnaMail.Value);
        var member = TestPharmacies.AddMember(
            pharmacy,
            PersonIdentifier.From(Guid.CreateVersion7()),
            MembershipRole.Employee);

        await LosingAsync(() => InviteAsync(pharmacy, "ben@example.org"));
        await LosingAsync(() => RenewAsync(pharmacy, invited));
        await LosingAsync(() => AcceptAsync(pharmacy, invited));
        await LosingAsync(() => RevokeAsync(pharmacy, TestPharmacies.Invite(pharmacy, "eva@example.org")));
        await LosingAsync(() => ChangeAsync(pharmacy, member));
        await LosingAsync(() => EndAsync(pharmacy, member));
        await LosingAsync(RequestErasureAsync);
        var erasure = StoredErasure();
        erasure.CompleteStep(ErasureModule.Organisation, Timestamp.From(Start));
        await LosingAsync(() => RecordAccountDeletedAsync(erasure));

        store.Commits.ShouldBe(0);
        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_change_is_not_logged()
    {
        var pharmacy = Stored();
        var founder = TestPharmacies.FounderOf(pharmacy);

        (await EndAsync(pharmacy, founder) is ApiError).ShouldBeTrue("the last manager left");
        (await RevokeAsync(pharmacy, founder) is ApiError).ShouldBeTrue("an active membership was revoked");

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_the_id_of_a_person()
    {
        await RegisterAsync();
        var pharmacy = store.Stored.ShouldHaveSingleItem();
        var membership = (await InviteAsync(pharmacy)).ShouldSucceed();
        time.Advance(TimeSpan.FromDays(1));
        await RenewAsync(pharmacy, membership);
        await AcceptAsync(pharmacy, membership);
        await ChangeAsync(pharmacy, membership);
        await EndAsync(pharmacy, membership);
        await RevokeAsync(pharmacy, (await InviteAsync(pharmacy, "ben@example.org")).ShouldSucceed());
        await RequestErasureAsync();
        var erasure = store.StoredErasures.ShouldHaveSingleItem();
        await CompleteAsync(erasure, "organisation");
        await CompleteAsync(erasure, "learning");
        await CompleteAsync(erasure, "keycloak");

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(12);
        foreach (var entry in entries)
        {
            foreach (var person in (PersonIdentifier[])[Owner, Anna, Support])
            {
                entry.Message.ShouldNotContain(person.Value.ToString());
                entry.StructuredState.ShouldNotBeNull().ShouldAllBe(value => value.Value != person.Value.ToString());
            }
        }
    }

    private async Task LosingAsync<TValue>(Func<Task<Result<TValue>>> changeAsync)
        where TValue : notnull
    {
        store.LoseNextCommit();
        (await changeAsync() is ApiError).ShouldBeTrue("the lost commit was answered as a success");
    }

    private Task<Result<PharmacyIdentifier>> RegisterAsync()
    {
        var register = new RegisterPharmacy(
            PharmacyName.From("Stadt-Apotheke"),
            JobFunction.Pharmacist,
            Owner,
            DisplayName.From("Olaf Owner"),
            AccountEmail.From(EmailAddress.From("owner@example.org"), EmailVerification.Verified));
        return new RegisterPharmacyHandler(
            store,
            store,
            store,
            time,
            Logger<RegisterPharmacyHandler>()).HandleAsync(register, TestContext.Current.CancellationToken);
    }

    private Task<Result<MembershipIdentifier>> InviteAsync(
        Pharmacy pharmacy,
        string address = "anna@example.org")
    {
        var invite = new InviteMember(
            pharmacy.Id,
            Owner,
            EmailAddress.From(address),
            JobFunction.Pta,
            MembershipRole.Employee);
        return new InviteMemberHandler(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            Logger<InviteMemberHandler>()).HandleAsync(invite, TestContext.Current.CancellationToken);
    }

    private Task<Result<Unit>> RenewAsync(
        Pharmacy pharmacy,
        MembershipIdentifier membership) =>
        new RenewInvitationHandler(
            store,
            store,
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            InvitationMailLimits.Default,
            RecipientAndSenderMailLimits.Default,
            Logger<RenewInvitationHandler>()).HandleAsync(
            new RenewInvitation(pharmacy.Id, membership, Owner),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> RevokeAsync(
        Pharmacy pharmacy,
        MembershipIdentifier membership) =>
        new RevokeInvitationHandler(store, store, Logger<RevokeInvitationHandler>()).HandleAsync(
            new RevokeInvitation(pharmacy.Id, membership, Owner),
            TestContext.Current.CancellationToken);

    private Task<Result<PharmacyIdentifier>> AcceptAsync(
        Pharmacy pharmacy,
        MembershipIdentifier membership)
    {
        var token = TestPharmacies.Token();
        var now = Timestamp.From(time.GetUtcNow());
        // The invitation as its mail left it: renewed at the time the test accepts it at, and its link issued.
        _ = pharmacy.RenewInvitation(membership, now, InvitationMailLimits.Default);
        (pharmacy.IssueInvitationLink(membership, token, now) is Timestamp).ShouldBeTrue();
        var accept = new AcceptInvitation(
            token,
            Anna,
            DisplayName.From("Anna Berger"),
            AccountEmail.From(AnnaMail, EmailVerification.Verified));
        return new AcceptInvitationHandler(
            store,
            store,
            store,
            new FakeDatabaseClock(time),
            Logger<AcceptInvitationHandler>()).HandleAsync(accept, TestContext.Current.CancellationToken);
    }

    private Task<Result<Unit>> ChangeAsync(
        Pharmacy pharmacy,
        MembershipIdentifier membership) =>
        new ChangeMembershipHandler(store, store, Logger<ChangeMembershipHandler>()).HandleAsync(
            new ChangeMembership(pharmacy.Id, membership, Owner, JobFunction.Pka, MembershipRole.Manager),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> EndAsync(
        Pharmacy pharmacy,
        MembershipIdentifier membership) =>
        new EndMembershipHandler(store, store, time, Logger<EndMembershipHandler>()).HandleAsync(
            new EndMembership(pharmacy.Id, membership, Owner),
            TestContext.Current.CancellationToken);

    private Task<Result<RequestedErasure>> RequestErasureAsync() =>
        new RequestErasureHandler(
            store,
            store,
            store,
            time,
            ErasureAlertSettings.Default,
            Logger<RequestErasureHandler>()).HandleAsync(
            new RequestErasure(Anna, Support),
            TestContext.Current.CancellationToken);

    private Task<Result<Unit>> RecordAccountDeletedAsync(Erasure erasure) =>
        new RecordErasureAccountDeletedHandler(
            store,
            accounts,
            store,
            time,
            Logger<RecordErasureAccountDeletedHandler>()).HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

    /// <summary>The module's step of the erasure as it reaches Organisation: its completion, or Organisation's own work.</summary>
    private Task CompleteAsync(
        Erasure erasure,
        string module)
    {
        var id = erasure.Id.Value;
        var cancellationToken = TestContext.Current.CancellationToken;
        return module switch
        {
            "learning" => new LearningErasureCompletedV1Consumer(
                store,
                store,
                time,
                Logger<LearningErasureCompletedV1Consumer>()).HandleAsync(new(id), cancellationToken),
            "certification" => new CertificationErasureCompletedV1Consumer(
                store,
                store,
                time,
                Logger<CertificationErasureCompletedV1Consumer>()).HandleAsync(new(id), cancellationToken),
            "compliance" => new ComplianceErasureCompletedV1Consumer(
                store,
                store,
                time,
                Logger<ComplianceErasureCompletedV1Consumer>()).HandleAsync(new(id), cancellationToken),
            "editorial" => new EditorialErasureCompletedV1Consumer(
                store,
                store,
                time,
                Logger<EditorialErasureCompletedV1Consumer>()).HandleAsync(new(id), cancellationToken),
            "organisation" => new ErasureConfirmationMailRequestedV1Consumer(
                store,
                store,
                store,
                store,
                store,
                Substitute.For<IMailSender>(),
                accounts,
                time,
                Logger<ErasureConfirmationMailRequestedV1Consumer>()).HandleAsync(
                new(id, Anna.Value),
                cancellationToken),
            "keycloak" => new AccountDeletionRequestedV1Consumer(
                store,
                accounts,
                store,
                time,
                Logger<AccountDeletionRequestedV1Consumer>()).HandleAsync(new(id, Anna.Value), cancellationToken),
            _ => throw new InvalidOperationException($"{module} has no step."),
        };
    }

    /// <summary>A pharmacy the owner manages, stored as if committed earlier.</summary>
    private Pharmacy Stored() => TestPharmacies.Register(Owner).Stored(store);

    private Erasure StoredErasure()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Anna, Support, Timestamp.From(Start));
        store.StoredErasures.Add(erasure);
        return erasure;
    }

    private FakeLogger<T> Logger<T>() => new(log);

    private FakeLogRecord ShouldTell(
        string template,
        Pharmacy pharmacy,
        MembershipIdentifier? membership = null)
    {
        var entry = OnlyEntry(template);
        entry.GetStructuredStateValue("Pharmacy").ShouldBe(pharmacy.Id.Value.ToString());
        entry.GetStructuredStateValue("Membership").ShouldBe(membership?.Value.ToString());
        return entry;
    }

    private FakeLogRecord OnlyEntry(string template)
    {
        var entry = log.GetSnapshot()
            .Where(record => record.GetStructuredStateValue("{OriginalFormat}") == template)
            .ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        return entry;
    }
}
