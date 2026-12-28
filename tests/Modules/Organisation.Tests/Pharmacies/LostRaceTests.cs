using Microsoft.Extensions.Logging.Abstractions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.ChangeMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.EndMembership;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

/// <summary>A change whose pharmacy another save changed since it was loaded is refused as a conflict, not a fault.</summary>
public class LostRaceTests
{
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());

    private readonly InMemoryPharmacyStore store = new();
    private readonly Pharmacy pharmacy;
    private readonly MembershipIdentifier anna;

    public LostRaceTests()
    {
        pharmacy = TestPharmacies.Register(Owner);
        anna = TestPharmacies.AddMember(pharmacy, Anna, MembershipRole.Employee, JobFunction.Pta);
        pharmacy.Stored(store);
        store.LoseNextCommit();
    }

    [Fact]
    public async Task An_ended_membership_that_lost_the_race_is_told_the_pharmacy_changed_and_nothing_is_announced()
    {
        var ended = await new EndMembershipHandler(
            store,
            store,
            new FakeTimeProvider(),
            NullLogger<EndMembershipHandler>.Instance)
            .HandleAsync(new EndMembership(pharmacy.Id, anna, Owner), TestContext.Current.CancellationToken);

        ShouldBeChanged(ended);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_changed_membership_that_lost_the_race_is_told_the_pharmacy_changed()
    {
        var changed = await new ChangeMembershipHandler(store, store, NullLogger<ChangeMembershipHandler>.Instance)
            .HandleAsync(
                new ChangeMembership(pharmacy.Id, anna, Owner, JobFunction.Pka, MembershipRole.Manager),
                TestContext.Current.CancellationToken);

        ShouldBeChanged(changed);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_accept_that_lost_the_race_is_a_conflict_that_names_no_pharmacy_and_nothing_is_announced()
    {
        var token = InvitationToken.From(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)));
        var email = EmailAddress.From("bert@example.org");
        var invitation = pharmacy.Invite(
            MembershipIdentifier.New(),
            email,
            JobFunction.Pta,
            MembershipRole.Employee,
            TestPharmacies.RegisteredAt,
            InvitationMailLimits.Default).ShouldSucceed();
        (pharmacy.IssueInvitationLink(invitation, token, TestPharmacies.RegisteredAt) is Timestamp).ShouldBeTrue();
        pharmacy.ClearDomainEvents();

        var acceptInvitation = new AcceptInvitation(
            token,
            PersonIdentifier.From(Guid.CreateVersion7()),
            DisplayName.From("Bert Klein"),
            AccountEmail.From(email, EmailVerification.Verified));
        var accepted = await BothClocks.Accept(store, new FakeTimeProvider(TestPharmacies.RegisteredAt.Value))
            .HandleAsync(acceptInvitation, TestContext.Current.CancellationToken);

        (accepted is ApiError).ShouldBeTrue("the lost commit was answered as a success");
        var error = accepted.ShouldBeRefused();
        error.ShouldBe(PharmacyFailures.InvitationChanged());
        error.Code.ShouldBe("organisation.invitation-changed");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        error.Message.ShouldNotContain(pharmacy.Id.Value.ToString(), Case.Insensitive);
        error.Message.ShouldNotContain(pharmacy.Id.Value.ToString("N"), Case.Insensitive);
        store.Commits.ShouldBe(0);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_unit_of_work_that_did_not_lose_a_race_commits_and_says_so()
    {
        var unitOfWork = new InMemoryPharmacyStore();
        IOrganisationUnitOfWork organisation = unitOfWork;

        ((await organisation.TryCommitAsync(TestContext.Current.CancellationToken)) is Unit).ShouldBeTrue();

        unitOfWork.Commits.ShouldBe(1);
    }

    private void ShouldBeChanged<TValue>(Result<TValue> result)
        where TValue : notnull
    {
        (result is ApiError).ShouldBeTrue("the lost commit was answered as a success");
        var error = result.ShouldBeRefused();
        error.ShouldBe(PharmacyFailures.Changed(pharmacy.Id));
        error.Code.ShouldBe("organisation.pharmacy-changed");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
    }
}
