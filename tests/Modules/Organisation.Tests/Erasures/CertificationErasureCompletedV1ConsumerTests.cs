using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// Certification announced that it has done its part of an erasure (#115): Organisation records the step
/// <c>certification</c> once, at its own clock. A redelivery adds nothing, and an erasure Organisation does not know is
/// logged and dropped.
/// </summary>
public class CertificationErasureCompletedV1ConsumerTests
{
    private static readonly PersonIdentifier Support = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly DateTimeOffset Start = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly ErasureModule Certification = ErasureModule.From("certification");

    private readonly InMemoryPharmacyStore store = new();
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeLogger<CertificationErasureCompletedV1Consumer> logger = new();

    [Fact]
    public async Task The_certification_step_is_recorded_at_organisations_clock_once_committed()
    {
        var erasure = Logged();
        erasure.CompleteStep(ErasureModule.Organisation, Timestamp.From(Start));
        time.Advance(TimeSpan.FromMinutes(3));

        await Consumer().HandleAsync(
            new CertificationErasureCompletedV1(erasure.Id.Value),
            TestContext.Current.CancellationToken);

        erasure.Steps.Select(step => step.Module).ShouldBe([ErasureModule.Organisation, Certification]);
        erasure.Steps.Single(step => step.Module == Certification).CompletedAt.ShouldBe(Timestamp.From(Start.AddMinutes(3)));
        store.Commits.ShouldBe(1);
        store.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_completion_delivered_twice_is_recorded_once_as_it_first_arrived()
    {
        var erasure = Logged();
        var completed = new CertificationErasureCompletedV1(erasure.Id.Value);
        await Consumer().HandleAsync(completed, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromMinutes(5));

        await Consumer().HandleAsync(completed, TestContext.Current.CancellationToken);

        erasure.Steps.ShouldHaveSingleItem().CompletedAt.ShouldBe(Timestamp.From(Start));
        erasure.Steps.ShouldHaveSingleItem().Module.ShouldBe(Certification);
    }

    [Fact]
    public async Task An_unknown_erasure_is_logged_and_dropped()
    {
        var unknown = Guid.CreateVersion7();

        await Consumer().HandleAsync(
            new CertificationErasureCompletedV1(unknown),
            TestContext.Current.CancellationToken);

        store.Commits.ShouldBe(0);
        store.StoredErasures.ShouldBeEmpty();
        var logged = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        logged.Level.ShouldBe(LogLevel.Warning);
        logged.Message.ShouldContain(unknown.ToString());
    }

    [Fact]
    public async Task An_empty_erasure_id_is_refused_by_its_name_and_nothing_committed()
    {
        var refused = await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            new CertificationErasureCompletedV1(Guid.Empty),
            TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(CertificationErasureCompletedV1.ErasureId));
        store.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task No_message_is_refused_and_nothing_committed()
    {
        await Should.ThrowAsync<GuardException>(() => Consumer().HandleAsync(
            null!,
            TestContext.Current.CancellationToken));

        store.Commits.ShouldBe(0);
    }

    private CertificationErasureCompletedV1Consumer Consumer() => new(store, store, time, logger);

    private Erasure Logged()
    {
        var erasure = Erasure.Request(
            ErasureIdentifier.New(),
            PersonIdentifier.From(Guid.CreateVersion7()),
            Support,
            Timestamp.From(Start));
        store.StoredErasures.Add(erasure);
        return erasure;
    }
}
