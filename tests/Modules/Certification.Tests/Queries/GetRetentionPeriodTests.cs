using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.GetRetentionPeriod;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Queries;

/// <summary>
/// #391: the pharmacy's manager reads its retention period: the years it chose, or five and that it is the default
/// while it chose none. The caller is checked as for setting it (docs/adr/0003).
/// </summary>
public class GetRetentionPeriodTests
{
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly InMemoryMembershipStore memberships = new();
    private readonly InMemoryPharmacyRetentionStore retention = new();
    private readonly PharmacyIdentifier pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier manager = PersonIdentifier.From(Guid.CreateVersion7());

    [Fact]
    public async Task A_pharmacy_that_chose_nothing_keeps_the_default_of_five_years()
    {
        Start(MembershipRole.Manager);

        var result = await HandleAsync();

        (result is CertificationRetentionPeriodDto).ShouldBeTrue(result is ApiError failure ? failure.Code : string.Empty);
        var answered = result.Value.ShouldBeOfType<CertificationRetentionPeriodDto>();
        answered.ShouldBe(new CertificationRetentionPeriodDto(5, true));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(5)]
    public async Task A_pharmacy_that_chose_a_period_keeps_it_and_it_is_no_default(int years)
    {
        Start(MembershipRole.Manager);
        retention.Keep(pharmacy, years);

        var result = await HandleAsync();

        (result is CertificationRetentionPeriodDto).ShouldBeTrue(result is ApiError failure ? failure.Code : string.Empty);
        var answered = result.Value.ShouldBeOfType<CertificationRetentionPeriodDto>();
        answered.ShouldBe(new CertificationRetentionPeriodDto(years, false));
    }

    [Fact]
    public async Task An_employee_is_forbidden()
    {
        Start(MembershipRole.Employee);

        var result = await HandleAsync();

        ShouldBeRefused(result, HttpStatusCode.Forbidden, "certification.capability-missing");
    }

    [Fact]
    public async Task Someone_who_is_no_member_is_told_the_pharmacy_is_not_found()
    {
        Start(MembershipRole.Manager, PharmacyIdentifier.From(Guid.CreateVersion7()));

        var result = await HandleAsync();

        ShouldBeRefused(result, HttpStatusCode.NotFound, "certification.pharmacy-not-found");
    }

    private Task<Result<CertificationRetentionPeriodDto>> HandleAsync() =>
        new GetRetentionPeriodHandler(memberships, retention)
            .HandleAsync(new GetRetentionPeriod(pharmacy, manager), TestContext.Current.CancellationToken);

    private void Start(
        MembershipRole role,
        PharmacyIdentifier? where = null) =>
        memberships.Memberships.Add(Membership.Started(
            MembershipIdentifier.From(Guid.CreateVersion7()),
            manager,
            where ?? pharmacy,
            HolderName.From("Anna Berger"),
            role,
            Timestamp.From(LongAgo)));

    private static void ShouldBeRefused(
        Result<CertificationRetentionPeriodDto> result,
        HttpStatusCode status,
        string code)
    {
        (result is ApiError).ShouldBeTrue(result is CertificationRetentionPeriodDto answered ? $"answered {answered}" : string.Empty);
        var error = result.Value.ShouldBeAssignableTo<ApiError>();
        error.Code.ShouldBe(code);
        error.Status.ShouldBe(status);
    }
}
