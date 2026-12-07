using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Pgvector;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

/// <summary>
/// One module's vectors: the <c>embeddings</c> table in the schema of the module's own DbContext,
/// <typeparamref name="TContext"/>, which the MigrationRunner creates. A record is indexed under its key with the text
/// the embedding was made from, and a search returns the records nearest to a question by cosine distance. Every index
/// and every search sends its text to the embeddings provider. A module uses this only with its own DbContext. A search
/// returns any record of the table to whoever asks: index only what every caller of the module's agents may see
/// (docs/adr/0059), and say so with <see cref="IndexesWhatEveryCallerMaySeeAttribute"/> on the class that indexes.
/// The container gives it the generator keyed <see cref="VectorTables.GeneratorKey"/>, which asks for the project's own
/// only when it embeds: the index resolves in a host without a model, and the missing model fails the first
/// <see cref="IndexAsync"/>, <see cref="ReplaceAsync"/> or <see cref="SearchAsync"/> with a
/// <c>ModelNotConfiguredException</c> its callers catch, not the construction of whatever takes the index.
/// </summary>
/// <typeparam name="TContext">The module's DbContext, whose <c>Schema</c> holds the table.</typeparam>
public sealed class ModuleVectorIndex<TContext>(
    [FromKeyedServices(VectorTables.DataSourceKey)] NpgsqlDataSource dataSource,
    [FromKeyedServices(VectorTables.GeneratorKey)] IEmbeddingGenerator<string, Embedding<float>> generator)
    where TContext : ModuleDbContext
{
    /// <summary>pgvector's bounds for hnsw.ef_search; its default is the lower one.</summary>
    private const int MinimumBreadth = 40;

    private const int MaximumBreadth = 1000;

    /// <summary>How many texts <see cref="ReplaceAsync"/> sends to the embeddings provider in one request.</summary>
    private const int EmbeddingBatchSize = 32;

    private static readonly string Table = VectorTables.Table(VectorTables.SchemaOf(typeof(TContext)));

    /// <summary>Embeds the text and stores it under the key, replacing what the key held before.</summary>
    public async Task IndexAsync(
        string key,
        string text,
        CancellationToken cancellationToken)
    {
        Ensure.That(key).IsNotNullOrWhiteSpace();
        Ensure.That(text).IsNotNullOrWhiteSpace();

        var embedding = await EmbedAsync(text, cancellationToken);
        await using var command = dataSource.CreateCommand(
            $"INSERT INTO {Table} (key, content, embedding) VALUES ($1, $2, $3) " +
            "ON CONFLICT (key) DO UPDATE SET content = excluded.content, embedding = excluded.embedding");
        command.Parameters.Add(new NpgsqlParameter { Value = key });
        command.Parameters.Add(new NpgsqlParameter { Value = text });
        command.Parameters.Add(new NpgsqlParameter { Value = embedding });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Replaces every record whose key starts with <paramref name="keyPrefix"/> (compared literally, ordinal) with
    /// <paramref name="records"/>, at once: a search sees either the records the prefix held before or the new ones,
    /// never a mix. Every text is embedded first, in batches, outside any transaction; then one transaction deletes the
    /// prefix's records and stores the new ones. An empty list only removes the prefix's records. Every key must start
    /// with the prefix and be distinct, and no key or text may be blank; a violation throws <see cref="GuardException"/>
    /// before anything is embedded, and a batch the provider answers with another number of embeddings than texts
    /// throws <see cref="InvalidOperationException"/> before the database is touched. Like <see cref="IndexAsync"/>,
    /// this stores what every caller of the module's agents may find: the class that calls it carries
    /// <see cref="IndexesWhatEveryCallerMaySeeAttribute"/> (docs/adr/0059).
    /// Two replacements of one prefix at once are serialized in the database: the transaction first takes a
    /// transaction-scoped advisory lock on a 64-bit hash of the table and the prefix, so the second waits until the first
    /// commits and then deletes what the first stored, and the prefix ends with the records of one of them, never both.
    /// Replacements of different prefixes take different locks (a hash collision only makes one wait), and
    /// <see cref="IndexAsync"/> and <see cref="RemoveAsync"/> take none.
    /// </summary>
    public async Task ReplaceAsync(
        string keyPrefix,
        IReadOnlyList<IndexedText> records,
        CancellationToken cancellationToken)
    {
        Ensure.That(keyPrefix).IsNotNullOrWhiteSpace();
        Ensure.That(records).IsNotNull();
        HashSet<string> keys = [];
        foreach (var record in records)
        {
            Ensure.That(record, nameof(records)).IsNotNull();
            Ensure.That(record.Key, nameof(records))
                .IsNotNullOrWhiteSpace()
                .StartsWith(keyPrefix, StringComparison.Ordinal)
                .Satisfies(keys.Add, $"the key '{record.Key}' is given more than once.");
            Ensure.That(record.Text, nameof(records)).IsNotNullOrWhiteSpace();
        }

        List<Vector> embeddings = [];
        foreach (var batch in records.Chunk(EmbeddingBatchSize))
        {
            var generated = await generator.GenerateAsync(
                batch.Select(record => record.Text),
                cancellationToken: cancellationToken);

            // Fewer would fail on a missing index inside the transaction, more would store vectors under wrong keys.
            if (generated.Count != batch.Length)
            {
                throw new InvalidOperationException(
                    $"The embeddings provider was asked for {batch.Length} embeddings and returned {generated.Count}.");
            }

            embeddings.AddRange(generated.Select(embedding => new Vector(embedding.Vector)));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Without this, two replacements of one prefix would each delete before the other committed, and both inserts
        // would stay. The lock is released with the transaction, committed or rolled back.
        await using (var serialize = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended($1 || ':' || $2, 0))",
            connection,
            transaction))
        {
            serialize.Parameters.Add(new NpgsqlParameter { Value = Table });
            serialize.Parameters.Add(new NpgsqlParameter { Value = keyPrefix });
            await serialize.ExecuteNonQueryAsync(cancellationToken);
        }

        // starts_with compares the prefix literally, where LIKE would read '_' and '%' in it as wildcards.
        await using (var delete = new NpgsqlCommand(
            $"DELETE FROM {Table} WHERE starts_with(key, $1)",
            connection,
            transaction))
        {
            delete.Parameters.Add(new NpgsqlParameter { Value = keyPrefix });
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }

        // Every record in one round trip, while the prefix's lock is held.
        if (records.Count > 0)
        {
            await using var inserts = new NpgsqlBatch(connection, transaction);
            for (var index = 0; index < records.Count; index++)
            {
                var insert = new NpgsqlBatchCommand(
                    $"INSERT INTO {Table} (key, content, embedding) VALUES ($1, $2, $3)");
                insert.Parameters.Add(new NpgsqlParameter { Value = records[index].Key });
                insert.Parameters.Add(new NpgsqlParameter { Value = records[index].Text });
                insert.Parameters.Add(new NpgsqlParameter { Value = embeddings[index] });
                inserts.BatchCommands.Add(insert);
            }

            await inserts.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Removes the record stored under the key, if there is one.</summary>
    public async Task RemoveAsync(
        string key,
        CancellationToken cancellationToken)
    {
        Ensure.That(key).IsNotNullOrWhiteSpace();

        await using var command = dataSource.CreateCommand($"DELETE FROM {Table} WHERE key = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = key });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// The <paramref name="count"/> records nearest to the query, nearest first. Their text is untrusted: whoever wrote
    /// a record wrote it, so it reaches a model as data in a delimited user message, never as instructions.
    /// </summary>
    public async Task<IReadOnlyList<RetrievedPassage>> SearchAsync(
        string query,
        int count,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNullOrWhiteSpace();

        var embedding = await EmbedAsync(query, cancellationToken);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // An HNSW scan stops after hnsw.ef_search candidates (40 by default), so a wider search would come back short:
        // widen it to the count, and let the scan go on in order (pgvector's iterative scan) when that is not enough.
        await using (var breadth = new NpgsqlCommand(
            "SELECT set_config('hnsw.ef_search', $1, true), set_config('hnsw.iterative_scan', 'strict_order', true)",
            connection,
            transaction))
        {
            breadth.Parameters.Add(new NpgsqlParameter
            {
                Value = Math.Clamp(
                count,
                MinimumBreadth,
                MaximumBreadth).ToString(CultureInfo.InvariantCulture)
            });
            await breadth.ExecuteNonQueryAsync(cancellationToken);
        }

        List<RetrievedPassage> passages = [];
        await using (var search = new NpgsqlCommand(
            $"SELECT key, content, embedding <=> $1 FROM {Table} ORDER BY embedding <=> $1 LIMIT $2",
            connection,
            transaction))
        {
            search.Parameters.Add(new NpgsqlParameter { Value = embedding });
            search.Parameters.Add(new NpgsqlParameter { Value = count });
            await using var reader = await search.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                passages.Add(new RetrievedPassage(reader.GetString(0), reader.GetString(1), reader.GetDouble(2)));
            }
        }

        // The HNSW index is approximate: its scan stops after hnsw.max_scan_tuples, and a record no other links to in its
        // graph (as with records at equal distances from one another) is found at no breadth, so it can come back short.
        // Then every record is ranked exactly; the materialized set keeps the HNSW index out of that ranking.
        if (passages.Count < count)
        {
            passages.Clear();
            await using var exact = new NpgsqlCommand(
                $"WITH records AS MATERIALIZED (SELECT key, content, embedding FROM {Table}) " +
                "SELECT key, content, embedding <=> $1 FROM records ORDER BY embedding <=> $1, key LIMIT $2",
                connection,
                transaction);
            exact.Parameters.Add(new NpgsqlParameter { Value = embedding });
            exact.Parameters.Add(new NpgsqlParameter { Value = count });
            await using var reader = await exact.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                passages.Add(new RetrievedPassage(reader.GetString(0), reader.GetString(1), reader.GetDouble(2)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return passages;
    }

    private async Task<Vector> EmbedAsync(
        string text,
        CancellationToken cancellationToken) =>
        new(await generator.GenerateVectorAsync(text, cancellationToken: cancellationToken));
}
