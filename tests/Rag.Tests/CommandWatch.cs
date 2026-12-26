using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// Keeps the SQL a context reads with, and runs <see cref="BeforeReading"/> once, just before the first command that
/// names its table: a change another connection commits there lands between two queries of one read.
/// </summary>
internal sealed class CommandWatch : DbCommandInterceptor
{
    public List<string> Commands { get; } = [];

    public (string Table, Func<Task> Change)? BeforeReading { get; set; }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);
        if (BeforeReading is var (table, change) && command.CommandText.Contains(table, StringComparison.Ordinal))
        {
            BeforeReading = null;
            await change();
        }

        return result;
    }
}
