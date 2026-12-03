using Aspire.Hosting.Testing;
using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The modules complete an erasure's steps at about the same time (#587). Each save loads the erasure first, and every
/// save here loads it before any of them saves, the shape of the race on CI: all of them are recorded at once, since a
/// step races only on its own key. The erasure's own row (the person the step keycloak releases, the confirmation) is
/// still guarded by its row version, so of two saves that change it the second loses.
/// </summary>
public class ErasureStepRacesTests(AspireFixture aspire)
{
    private static readonly string[] Modules = ["organisation", "compliance", "editorial", "learning", "certification"];

    [Fact]
    public async Task Every_modules_step_saved_at_once_is_recorded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var id = await RequestAsync(connectionString, cancellationToken);

        var contexts = Modules.Select(_ => Context(connectionString)).ToList();
        try
        {
            var loaded = new List<Erasure>();
            foreach (var context in contexts)
            {
                loaded.Add(await context.Set<Erasure>().SingleAsync(erasure => erasure.Id == id, cancellationToken));
            }

            var now = Timestamp.From(TimeProvider.System.GetUtcNow());
            for (var index = 0; index < Modules.Length; index++)
            {
                loaded[index].CompleteStep(ErasureModule.From(Modules[index]), now);
            }

            await Task.WhenAll(contexts.Select(context => context.SaveChangesAsync(cancellationToken)));
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }

        await using var reader = Context(connectionString);
        var read = await reader.Set<Erasure>().AsNoTracking().SingleAsync(erasure => erasure.Id == id, cancellationToken);
        read.Steps.Select(step => step.Module.Value).Order(StringComparer.Ordinal).ShouldBe(Modules.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_step_keycloak_and_the_confirmation_saved_at_once_still_race_on_the_erasure()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await ConnectionStringAsync(cancellationToken);
        var id = await RequestAsync(connectionString, cancellationToken);
        var now = Timestamp.From(TimeProvider.System.GetUtcNow());

        await using var keycloak = Context(connectionString);
        await using var confirmation = Context(connectionString);
        var released = await keycloak.Set<Erasure>().SingleAsync(erasure => erasure.Id == id, cancellationToken);
        var confirmed = await confirmation.Set<Erasure>().SingleAsync(erasure => erasure.Id == id, cancellationToken);

        released.CompleteStep(ErasureModule.Keycloak, now);
        confirmed.ConfirmationHandled(ErasureConfirmation.Mailed, now);
        await keycloak.SaveChangesAsync(cancellationToken);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => confirmation.SaveChangesAsync(cancellationToken));
    }

    private static OrganisationDbContext Context(string connectionString)
    {
        var options = new DbContextOptionsBuilder<OrganisationDbContext>();
        options.UseNpgsql(connectionString);
        return new OrganisationDbContext(options.Options, NoServices.Instance);
    }

    private static async Task<ErasureId> RequestAsync(string connectionString, CancellationToken cancellationToken)
    {
        var erasure = Erasure.Request(
            ErasureId.New(),
            PersonId.From(Guid.CreateVersion7()),
            PersonId.From(Guid.CreateVersion7()),
            Timestamp.From(TimeProvider.System.GetUtcNow()));
        await using var context = Context(connectionString);
        context.Add(erasure);
        await context.SaveChangesAsync(cancellationToken);
        return erasure.Id;
    }

    private async Task<string> ConnectionStringAsync(CancellationToken cancellationToken) =>
        await aspire.App.GetConnectionStringAsync("organisation-database", cancellationToken)
            ?? throw new InvalidOperationException("The organisation database has no connection string.");
}
