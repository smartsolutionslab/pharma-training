using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>The erasure log in the module's database.</summary>
public sealed class ErasureStore(OrganisationDbContext context) : IErasureStore
{
    private readonly OrganisationDbContext context = context;

    public void Add(Erasure erasure) => context.Add(erasure);

    public async Task<Option<Erasure>> LoadAsync(ErasureId id, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().SingleOrDefaultAsync(erasure => erasure.Id == id, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    public async Task<Option<Erasure>> FindAsync(ErasureId id, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(erasure => erasure.Id == id, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    /// <summary>Only a pending erasure holds its person, and the unique index keeps it to one per person.</summary>
    public async Task<Option<Erasure>> FindPendingForAsync(PersonId person, CancellationToken cancellationToken) =>
        await context.Set<Erasure>().AsNoTracking().SingleOrDefaultAsync(erasure => erasure.Person == person, cancellationToken) is { } erasure
            ? Option<Erasure>.Some(erasure)
            : Option<Erasure>.None;

    /// <summary>
    /// Begins the unit of work's transaction if none is open and takes a transaction-scoped advisory lock on the
    /// requester, which ends with the transaction, committed or rolled back. A second request by the same actor waits
    /// here, and its count, read after the first commit, includes the first's erasure (#514's review).
    /// </summary>
    public async Task HoldRequesterAsync(PersonId requestedBy, CancellationToken cancellationToken)
    {
        Ensure.That(requestedBy).IsNotNull();

        if (context.Database.CurrentTransaction is null)
        {
            await context.Database.BeginTransactionAsync(cancellationToken);
        }

        var key = $"organisation.erasure-requester:{requestedBy.Value:D}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    public Task<int> CountRequestedByAsync(PersonId requestedBy, Timestamp since, CancellationToken cancellationToken) =>
        context.Set<Erasure>().AsNoTracking().CountAsync(erasure => erasure.RequestedBy == requestedBy && erasure.RequestedAt > since, cancellationToken);
}
