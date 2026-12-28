using System.Net;
using System.Security.Cryptography;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Queries.GetMyPharmacy;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

public class GetMyPharmacyTests
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly PersonIdentifier Owner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Anna = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly EmailAddress AnnaMail = EmailAddress.From("anna@example.org");

    [Fact]
    public async Task A_member_reads_the_pharmacy_with_their_own_membership()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = Register();
        store.Stored.Add(pharmacy);

        var mine = await new GetMyPharmacyHandler(store).HandleAsync(
            new GetMyPharmacy(pharmacy.Id, Owner),
            TestContext.Current.CancellationToken);

        var expected = new MyPharmacyDto(
            pharmacy.Id.Value,
            "Stadt-Apotheke",
            pharmacy.Memberships.Single().Id.Value,
            OrganisationMembershipRole.Manager,
            OrganisationJobFunction.Pharmacist,
            CanManageMembers: true,
            CanAssignCourses: true);
        mine.ShouldSucceed().ShouldBe(expected);
    }

    [Fact]
    public async Task A_pharmacy_I_am_not_an_active_member_of_is_not_found()
    {
        var store = new InMemoryPharmacyStore();
        var pharmacy = Register();
        (pharmacy.Invite(
            MembershipIdentifier.New(),
            AnnaMail,
            JobFunction.Pta,
            MembershipRole.Employee,
            Now,
            InvitationMailLimits.Default) is MembershipIdentifier).ShouldBeTrue();
        store.Stored.Add(pharmacy);
        var handler = new GetMyPharmacyHandler(store);

        var invited = await handler.HandleAsync(
            new GetMyPharmacy(pharmacy.Id, Anna),
            TestContext.Current.CancellationToken);
        var stranger = await handler.HandleAsync(
            new GetMyPharmacy(pharmacy.Id, PersonIdentifier.From(Guid.CreateVersion7())),
            TestContext.Current.CancellationToken);

        invited.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        invited.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        stranger.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        stranger.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_id_is_not_found()
    {
        var handler = new GetMyPharmacyHandler(new InMemoryPharmacyStore());

        var unknown = await handler.HandleAsync(
            new GetMyPharmacy(PharmacyIdentifier.New(), Owner),
            TestContext.Current.CancellationToken);

        unknown.ShouldBeRefused().Code.ShouldBe("organisation.pharmacy-not-found");
        unknown.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public void What_a_caller_gets_wrong_when_registering_is_refused_with_its_own_code_and_status()
    {
        PharmacyFailures.InvalidName().Code.ShouldBe("organisation.invalid-pharmacy-name");
        PharmacyFailures.InvalidName().Status.ShouldBe(HttpStatusCode.BadRequest);
        PharmacyFailures.InvalidJobFunction().Code.ShouldBe("organisation.invalid-job-function");
        PharmacyFailures.InvalidJobFunction().Status.ShouldBe(HttpStatusCode.BadRequest);
        PharmacyFailures.IdentityIncomplete().Code.ShouldBe("organisation.identity-incomplete");
        PharmacyFailures.IdentityIncomplete().Status.ShouldBe(HttpStatusCode.Forbidden);
        PharmacyFailures.NotFound(PharmacyIdentifier.New()).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Pharmacy Register() =>
        Pharmacy.Register(
            PharmacyIdentifier.New(),
            PharmacyName.From("Stadt-Apotheke"),
            MembershipIdentifier.New(),
            Owner,
            DisplayName.From("Olaf Owner"),
            EmailAddress.From("owner@example.com"),
            JobFunction.Pharmacist,
            Now);
}
