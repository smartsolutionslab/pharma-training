using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// A module's completed step races only on its own key, (erasure, module), not on the erasure's row version (#587): the
/// modules complete their steps at about the same time, and a save that moved the erasure's row for each step made all
/// but one of them lose and wait out the broker's backoff. What changes the erasure's own row (the step keycloak, which
/// releases the person, and the confirmation) still moves it.
/// </summary>
public sealed class ErasureStepRowVersionTests : IDisposable
{
    private static readonly Timestamp Now = Timestamp.From(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));

    private readonly OrganisationDbContext context = new OrganisationDbContextFactory().CreateDbContext([]);
    private readonly Erasure erasure = Erasure.Request(
        ErasureIdentifier.New(),
        PersonIdentifier.From(Guid.CreateVersion7()),
        PersonIdentifier.From(Guid.CreateVersion7()),
        Now);

    [Theory]
    [InlineData("organisation")]
    [InlineData("compliance")]
    [InlineData("editorial")]
    [InlineData("learning")]
    [InlineData("certification")]
    public async Task Completing_a_modules_step_leaves_the_erasures_row_alone(string module)
    {
        context.Attach(erasure);

        erasure.CompleteStep(ErasureModule.From(module), Now);
        await BumpAsync();

        context.Entry(erasure).State.ShouldBe(EntityState.Unchanged);
        context.Entry(erasure.Steps.ShouldHaveSingleItem()).State.ShouldBe(EntityState.Added);
    }

    [Fact]
    public async Task The_step_keycloak_still_updates_the_erasure_as_it_releases_the_person()
    {
        context.Attach(erasure);

        erasure.CompleteStep(ErasureModule.Keycloak, Now);
        await BumpAsync();

        context.Entry(erasure).State.ShouldBe(EntityState.Modified);
    }

    [Fact]
    public async Task A_handled_confirmation_still_updates_the_erasure()
    {
        context.Attach(erasure);

        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, Now);
        await BumpAsync();

        context.Entry(erasure).State.ShouldBe(EntityState.Modified);
    }

    public void Dispose() => context.Dispose();

    private async Task BumpAsync() =>
        await new RowVersionBump().SavingChangesAsync(
            new DbContextEventData(null!, null!, context),
            default,
            TestContext.Current.CancellationToken);
}
