using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>Catalog's side of the tests: the barrier that Catalog's inbox handled an envelope, and its tables read directly.</summary>
internal static class CatalogDatabase
{
    /// <summary>
    /// The barrier: Catalog's durable inbox marks the envelope handled once its consumer is done with it. A later message
    /// is no barrier, since a listener handles its messages in parallel.
    /// </summary>
    public static Task WaitUntilHandledAsync(
        AspireFixture aspire,
        Guid messageId,
        CancellationToken cancellationToken) =>
        InboxWait.WaitUntilHandledAsync(aspire, "catalog", messageId, cancellationToken);

    /// <summary>The rows a counting query finds for the id.</summary>
    public static async Task<long> CountAsync(
        AspireFixture aspire,
        string query,
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<NpgsqlConnection> OpenAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        var connectionString = await aspire.App.GetConnectionStringAsync("catalog-database", cancellationToken)
            ?? throw new InvalidOperationException("Catalog's database has no connection string.");
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
