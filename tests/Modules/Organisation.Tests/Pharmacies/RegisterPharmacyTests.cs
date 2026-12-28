using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RegisterPharmacy;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

public class RegisterPharmacyTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public async Task A_registered_pharmacy_is_stored_once_the_unit_of_work_commits_and_its_id_answered()
    {
        var store = new InMemoryPharmacyStore();

        var registered = await Handler(store).HandleAsync(
            Command("Stadt-Apotheke"),
            TestContext.Current.CancellationToken);

        var pharmacy = store.Stored.ShouldHaveSingleItem();
        registered.ShouldSucceed().ShouldBe(pharmacy.Id);
        registered.ShouldSucceed().Value.Version.ShouldBe(7);
        pharmacy.Name.ShouldBe(PharmacyName.From("Stadt-Apotheke"));
        pharmacy.RegisteredAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task The_founder_is_the_active_manager_with_the_job_function_name_address_and_person_given()
    {
        var store = new InMemoryPharmacyStore();

        await Handler(store).HandleAsync(
            Command("Stadt-Apotheke", JobFunction.Pta),
            TestContext.Current.CancellationToken);

        var founder = store.Stored.ShouldHaveSingleItem().Memberships.ShouldHaveSingleItem();
        founder.Status.ShouldBe(MembershipStatus.Active);
        founder.Role.ShouldBe(MembershipRole.Manager);
        founder.JobFunction.ShouldBe(JobFunction.Pta);
        founder.Active().Person.ShouldBe(Owner);
        founder.Active().Name.ShouldBe(DisplayName.From("Olaf Owner"));
        founder.Active().Email.ShouldBe(EmailAddress.From("owner@example.com"));
        founder.Active().StartedAt.ShouldBe(Timestamp.From(Start));
    }

    [Fact]
    public async Task Registering_publishes_that_the_pharmacy_was_registered_and_that_the_founders_membership_started_with_the_commit()
    {
        var store = new InMemoryPharmacyStore();
        var time = new FakeTimeProvider(Start);
        time.Advance(TimeSpan.FromMinutes(5));

        var registered = await new RegisterPharmacyHandler(
            store,
            store,
            store,
            time,
            NullLogger<RegisterPharmacyHandler>.Instance)
            .HandleAsync(Command("Stadt-Apotheke", JobFunction.Pharmacist), TestContext.Current.CancellationToken);

        var pharmacy = store.Stored.ShouldHaveSingleItem();
        var founder = pharmacy.Memberships.ShouldHaveSingleItem();
        store.Published.Count.ShouldBe(2);
        var pharmacyRegistered = store.Published.OfType<PharmacyRegisteredV1>().ShouldHaveSingleItem();
        pharmacyRegistered.PharmacyId.ShouldBe(registered.ShouldSucceed().Value);
        pharmacyRegistered.Name.ShouldBe("Stadt-Apotheke");
        var membershipStarted = store.Published.OfType<MembershipStartedV1>().ShouldHaveSingleItem();
        membershipStarted.MembershipId.ShouldBe(founder.Id.Value);
        membershipStarted.PersonId.ShouldBe(Owner.Value);
        membershipStarted.PharmacyId.ShouldBe(registered.ShouldSucceed().Value);
        membershipStarted.DisplayName.ShouldBe("Olaf Owner");
        membershipStarted.JobFunction.ShouldBe(JobFunctionV1.Pharmacist);
        membershipStarted.Role.ShouldBe(MembershipRoleV1.Manager);
        membershipStarted.StartedAt.ShouldBe(Start.AddMinutes(5));
    }

    [Fact]
    public async Task An_unverified_founder_is_refused_and_nothing_is_stored_published_or_committed()
    {
        var store = new InMemoryPharmacyStore();

        var refused = await Handler(store).HandleAsync(
            Command("Stadt-Apotheke", verification: EmailVerification.Unverified),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.email-not-verified");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Forbidden);
        store.Stored.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
    }

    // #513, owner decision 2: registering starts the founder's active membership, so it is refused while their erasure is pending.
    [Fact]
    public async Task A_founder_whose_erasure_is_pending_cannot_register_a_pharmacy()
    {
        var store = new InMemoryPharmacyStore();
        store.StoredErasures.Add(Erasure.Request(
            ErasureIdentifier.New(),
            Owner,
            PersonIdentifier.From(Guid.CreateVersion7()),
            Timestamp.From(Start.AddMinutes(-5))));

        var refused = await Handler(store).HandleAsync(
            Command("Stadt-Apotheke"),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("a founder whose erasure is pending registered a pharmacy");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-pending");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Stored.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the refusal ends the transaction that holds the founder at once");
    }

    // #513's review: a hold of the founder waited for past the lock timeout answers the retryable lost race, not a 500.
    [Fact]
    public async Task A_registration_whose_hold_times_out_answers_concurrent_save_and_saves_nothing()
    {
        var store = new InMemoryPharmacyStore { HoldsTimeOut = true };

        var refused = await Handler(store).HandleAsync(
            Command("Stadt-Apotheke"),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue("a registration whose hold timed out was saved");
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.Conflict);
        store.Stored.ShouldBeEmpty();
        store.Published.ShouldBeEmpty();
        store.Commits.ShouldBe(0);
        store.Rollbacks.ShouldBe(1, "the timed-out hold ends its transaction at once");
    }

    private static RegisterPharmacyHandler Handler(InMemoryPharmacyStore store) =>
        new(store, store, store, new FakeTimeProvider(Start), NullLogger<RegisterPharmacyHandler>.Instance);

    private static RegisterPharmacy Command(
        string name,
        JobFunction jobFunction = JobFunction.Pharmacist,
        EmailVerification verification = EmailVerification.Verified) =>
        new(
            PharmacyName.From(name),
            jobFunction,
            Owner,
            DisplayName.From("Olaf Owner"),
            AccountEmail.From(EmailAddress.From("owner@example.com"), verification));
}
