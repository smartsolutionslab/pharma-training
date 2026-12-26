using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>The vector tables each service's MigrationRunner run made in the service's own database: one per module schema, of the embeddings model's size, with an HNSW cosine index.</summary>
public sealed class VectorTablesTests(ApplicationDatabase database)
{
    [Fact]
    public async Task Every_modules_schema_has_an_embeddings_table_of_the_models_size_with_an_hnsw_cosine_index()
    {
        var modules = Directory.EnumerateFiles(
            AppContext.BaseDirectory,
            "SmartSolutionsLab.PharmaTraining.Modules.*.Infrastructure.dll")
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToList();

        List<string> missing = [.. modules
            .Where(module => !database.ServiceDatabases.Keys.Any(service => Infrastructure(service) == module))
            .Select(module => $"{module} has no service database.")];
        foreach (var (service, connectionString) in database.ServiceDatabases)
        {
            var schemas = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, Infrastructure(service)))
                .GetTypes()
                .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(ModuleDbContext).IsAssignableFrom(type))
                .Select(VectorTables.SchemaOf)
                .ToList();
            foreach (var schema in schemas)
            {
                missing.AddRange(await ProblemsAsync(schema, connectionString));
            }
        }

        missing.ShouldBeEmpty();
    }

    [Fact]
    public async Task Creating_the_tables_again_keeps_the_table_and_its_records()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string Schema = "rag_tests_again";
        await VectorTables.CreateAsync(database.ConnectionString, [Schema], cancellationToken);
        await ExecuteAsync($"INSERT INTO {VectorTables.Table(Schema)} (key, content, embedding) VALUES ('kept', 'kept', array_fill(1, ARRAY[{VectorTables.Dimensions}])::vector)");

        await VectorTables.CreateAsync(database.ConnectionString, [Schema], cancellationToken);

        (await ProblemsAsync(Schema, database.ConnectionString)).ShouldBeEmpty();
        (await ScalarAsync(
                    $"SELECT count(*)::text FROM {VectorTables.Table(Schema)}",
                    database.ConnectionString)).ShouldBe("1");
    }

    /// <summary>The project's name of a service's module's Infrastructure assembly: order-handling is OrderHandling's.</summary>
    private static string Infrastructure(string module) =>
        $"SmartSolutionsLab.PharmaTraining.Modules.{string.Concat(module.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]))}.Infrastructure.dll";

    private static async Task<List<string>> ProblemsAsync(
        string schema,
        string connectionString)
    {
        List<string> problems = [];
        var column = await ScalarAsync(
            $"SELECT format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid = to_regclass('{VectorTables.Table(schema).Replace("'", "''", StringComparison.Ordinal)}') AND attname = 'embedding'",
            connectionString);
        if (column != $"vector({VectorTables.Dimensions})")
        {
            problems.Add($"{schema}.embeddings has no embedding column of vector({VectorTables.Dimensions}) but '{column}'.");
        }

        var index = await ScalarAsync(
            $"SELECT string_agg(indexdef, '; ') FROM pg_indexes WHERE schemaname = '{schema.Replace("'", "''", StringComparison.Ordinal)}' AND tablename = 'embeddings'",
            connectionString);
        if (index?.Contains("USING hnsw (embedding vector_cosine_ops)", StringComparison.Ordinal) != true)
        {
            problems.Add($"{schema}.embeddings has no HNSW cosine index: '{index}'.");
        }

        return problems;
    }

    private static async Task<string?> ScalarAsync(
        string sql,
        string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
