using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// The module's database's clock: PostgreSQL's <c>statement_timestamp()</c>, the start of the statement that reads it.
/// Not <c>now()</c>, the start of the transaction: a command that holds a lock begins its transaction before it waits,
/// and must read the instant it goes on at, not the one it began to wait at (#513's review). Outside a transaction the
/// two are the same.
/// </summary>
public sealed class DatabaseClock(OrganisationDbContext context) : IDatabaseClock
{
    public async Task<Timestamp> NowAsync(CancellationToken cancellationToken)
    {
        var now = await context.Database.SqlQueryRaw<DateTimeOffset>("SELECT statement_timestamp() AS \"Value\"").SingleAsync(cancellationToken);
        return Timestamp.From(now);
    }
}
