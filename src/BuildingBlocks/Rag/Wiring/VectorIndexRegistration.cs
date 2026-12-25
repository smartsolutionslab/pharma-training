using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Microsoft.Extensions.DependencyInjection;

public static class VectorIndexRegistration
{
    private const string ConnectionStringName = "database";

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers <see cref="ModuleVectorIndex{TContext}"/> for every module, over the host's one data source of the connection
        /// string <c>database</c>, which knows the <c>vector</c> type. The connection string is read when an index is first
        /// needed; registering connects to nothing. The indexes take the project's embeddings generator through a
        /// <see cref="DeferredEmbeddingGenerator"/>, so an index resolves in a host without a model and the missing model
        /// fails the first operation that embeds, with the <c>ModelNotConfiguredException</c> its callers catch.
        /// </summary>
        public IServiceCollection AddModuleVectorIndexes(IConfiguration configuration)
        {
            Ensure.That(configuration).IsNotNull();

            return services
                // The provider disposes a data source it makes; this one is the process's, so it gets only the way to it.
                .AddKeyedSingleton<Func<NpgsqlDataSource>>(
                    VectorTables.DataSourceKey,
                    (_, _) => () => DatabaseDataSource.For(ConnectionString(configuration)))
                .AddKeyedSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
                    VectorTables.GeneratorKey,
                    (provider, _) => new DeferredEmbeddingGenerator(
                        provider.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>))
                .AddSingleton(typeof(ModuleVectorIndex<>));
        }
    }

    extension(IServiceProvider services)
    {
        /// <summary>
        /// Creates the vector extension and each module's <c>embeddings</c> table, in the schema of its DbContext. A step
        /// of the MigrationRunner, after the modules' migrations, so hosts never create tables.
        /// </summary>
        public Task CreateVectorTablesAsync(
            IEnumerable<Type> contexts,
            CancellationToken cancellationToken = default)
        {
            Ensure.That(contexts).IsNotNull();

            return VectorTables.CreateAsync(
                ConnectionString(services.GetRequiredService<IConfiguration>()),
                contexts.Select(VectorTables.SchemaOf),
                cancellationToken);
        }
    }

    private static string ConnectionString(IConfiguration configuration) =>
        configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing; Aspire provides it.");
}
