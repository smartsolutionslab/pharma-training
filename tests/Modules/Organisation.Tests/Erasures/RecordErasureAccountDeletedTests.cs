using Microsoft.Extensions.Logging.Abstractions;
using System.Reflection;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RecordErasureAccountDeleted;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// #559, owner decision (a): once an administrator has removed a staff or service account by hand, support records the
/// erasure's step <c>keycloak</c>. It is recorded, and the person forgotten, only when Keycloak has no account for the
/// person any more; while it has one, the request is refused with its own code; a step already recorded stays as it was.
/// </summary>
public class RecordErasureAccountDeletedTests
{
    private static readonly PersonIdentifier Support = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryPharmacyStore store = new();
    private readonly IAccounts accounts = Substitute.For<IAccounts>();
    private readonly FakeTimeProvider time = new(Start);
    private readonly PersonIdentifier person = PersonIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public async Task An_account_that_is_gone_records_the_keycloak_step_at_now_and_forgets_the_person()
    {
        var erasure = LeftOpen();
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns((Account?)null);
        time.Advance(TimeSpan.FromHours(3));

        var recorded = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (recorded is Unit).ShouldBeTrue();
        erasure.Steps.Single(step => step.Module == ErasureModule.Keycloak).CompletedAt.ShouldBe(Timestamp.From(Start.AddHours(3)));
        erasure.Person().ShouldBeNull("recording the account's step forgets the person (#539)");
        store.Commits.ShouldBe(1);
        await accounts.DidNotReceiveWithAnyArgs().DeleteAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task An_account_that_still_exists_is_refused_with_its_own_code_and_records_nothing()
    {
        var erasure = LeftOpen();
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns(StaffAccount());

        var refused = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-account-exists");
        refused.ShouldBeRefused().Status.ShouldBe(System.Net.HttpStatusCode.Conflict);
        erasure.HasCompleted(ErasureModule.Keycloak).ShouldBeFalse();
        erasure.Pending().Person.ShouldBe(person, "the person stays held while their account can still sign in");
        store.Commits.ShouldBe(0);
        await accounts.DidNotReceiveWithAnyArgs().DeleteAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_step_already_recorded_succeeds_without_asking_keycloak()
    {
        var erasure = LeftOpen();
        erasure.CompleteStep(ErasureModule.Keycloak, Timestamp.From(Start));

        var recorded = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (recorded is Unit).ShouldBeTrue();
        erasure.Steps.Single(step => step.Module == ErasureModule.Keycloak).CompletedAt.ShouldBe(Timestamp.From(Start));
        store.Commits.ShouldBe(0);
        await accounts.DidNotReceiveWithAnyArgs().FindAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task An_unknown_erasure_answers_not_found()
    {
        var unknown = ErasureIdentifier.New();

        var refused = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(unknown),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().ShouldBe(ErasureFailures.NotFound(unknown));
        store.Commits.ShouldBe(0);
    }

    /// <summary>
    /// An erasure whose confirmation was handled before #539 already forgot its person, so Keycloak cannot be asked about
    /// them: it is refused with its own code rather than recorded unchecked.
    /// </summary>
    [Fact]
    public async Task An_erasure_that_no_longer_knows_its_person_is_refused_with_its_own_code()
    {
        var erasure = LeftOpen();
        // As the database holds such a row: the domain no longer forgets the person before the step, so set it by hand.
        typeof(Erasure).GetProperty("Person", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(erasure, null);

        var refused = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-person-unknown");
        refused.ShouldBeRefused().Status.ShouldBe(System.Net.HttpStatusCode.Conflict);
        erasure.HasCompleted(ErasureModule.Keycloak).ShouldBeFalse();
        store.Commits.ShouldBe(0);
        await accounts.DidNotReceiveWithAnyArgs().FindAsync(default!, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// #573's review: before its confirmation is handled, Organisation has not yet forgotten the person, and the erasure's
    /// hold on them is what keeps a second request and new invitations away. So the step is refused until then, whatever
    /// Keycloak says, and Keycloak is not asked.
    /// </summary>
    [Fact]
    public async Task An_erasure_whose_confirmation_is_not_handled_yet_is_refused_with_its_own_code()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), person, Support, Timestamp.From(Start));
        store.StoredErasures.Add(erasure);
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns((Account?)null);

        var refused = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.erasure-confirmation-pending");
        refused.ShouldBeRefused().Status.ShouldBe(System.Net.HttpStatusCode.Conflict);
        erasure.HasCompleted(ErasureModule.Keycloak).ShouldBeFalse();
        erasure.Pending().Person.ShouldBe(person);
        store.Commits.ShouldBe(0);
        await accounts.DidNotReceiveWithAnyArgs().FindAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_save_that_lost_a_race_answers_concurrent_save()
    {
        var erasure = LeftOpen();
        accounts.FindAsync(person, Arg.Any<CancellationToken>()).Returns((Account?)null);
        store.LoseNextCommit();

        var refused = await Handler().HandleAsync(
            new RecordErasureAccountDeleted(erasure.Id),
            TestContext.Current.CancellationToken);

        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("organisation.concurrent-save");
    }

    private static Account StaffAccount() => new(
        EmailAddress.From("staff@example.org"),
        AccountKind.Staff);

    private RecordErasureAccountDeletedHandler Handler() => new(
        store,
        accounts,
        store,
        time,
        NullLogger<RecordErasureAccountDeletedHandler>.Instance);

    /// <summary>The erasure of a staff account as the account's consumer leaves it: confirmed, Organisation's step done, the step keycloak open.</summary>
    private Erasure LeftOpen()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), person, Support, Timestamp.From(Start));
        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, Timestamp.From(Start));
        erasure.CompleteStep(ErasureModule.Organisation, Timestamp.From(Start));
        store.StoredErasures.Add(erasure);
        return erasure;
    }
}
