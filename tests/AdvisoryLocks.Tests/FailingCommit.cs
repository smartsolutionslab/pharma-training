using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>Fails the commit of a module's DbContext, before PostgreSQL is asked for it, until it is told to stop.</summary>
public sealed class FailingCommit : DbTransactionInterceptor
{
    public const string Reason = "The DbContext's commit failed.";

    public bool Fails { get; set; } = true;

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        if (Fails) throw new InvalidOperationException(Reason);

        return base.TransactionCommittingAsync(
            transaction,
            eventData,
            result,
            cancellationToken);
    }
}
