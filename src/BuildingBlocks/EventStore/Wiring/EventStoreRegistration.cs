using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using JasperFx;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Wolverine.Marten;

namespace Microsoft.Extensions.DependencyInjection;

public static partial class EventStoreRegistration
{
    // The schema the host's messaging keeps Wolverine's envelopes in (src/Host/Wiring/Messaging.cs). A store left to
    // choose would keep them in the module's schema, where no table holds them.
    private const string MessageSchema = "wolverine";

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Gives the module its own Marten store when its Infrastructure project has adapters over one: classes whose
        /// constructor takes the module's I&lt;Module&gt;EventStore or an <see cref="IDocumentStore"/> (among other services).
        /// The store is registered under I&lt;Module&gt;EventStore and integrated with Wolverine's outbox, so the
        /// events a commit appends and the messages it sends share one transaction. Each adapter is registered once per scope, as
        /// itself and as the module's Application interfaces it implements (I&lt;Module&gt;AggregateStore, ...). The store never changes the
        /// database's schema; the MigrationRunner applies it (<see cref="ApplyEventStoreSchemasAsync"/>).
        /// </summary>
        public IServiceCollection AddModuleEventStore(
            Type module,
            IConfiguration configuration)
        {
            Ensure.That(module).IsNotNull();
            Ensure.That(configuration).IsNotNull();

            var infrastructure = ModuleAssemblies.Of(module, "Infrastructure");
            var eventStore = ModuleEventStore.Of(infrastructure);
            if (eventStore is null) return services;

            var connectionString = ModuleEventStore.ConnectionString(configuration);
            OwnMethod(nameof(AddStore))
                .MakeGenericMethod(eventStore.Store)
                .Invoke(
                    null,
                    [services, eventStore, connectionString, ModuleAssemblies.Of(module, "Application")]);

            return services;
        }

        /// <summary>
        /// Integrates every module's event store with Wolverine's outbox (IntegrateWithWolverine): a commit that publishes
        /// stores its outgoing messages in the event store's transaction. The host's, beside its messaging; a module's own
        /// registrations stay valid without Wolverine.
        /// </summary>
        public IServiceCollection AddEventStoresToMessaging(IReadOnlyList<IModule> modules)
        {
            Ensure.That(modules).IsNotNull();

            var stores = modules
                .Select(module => ModuleEventStore.Of(ModuleAssemblies.Of(module, "Infrastructure")))
                .OfType<ModuleEventStore>();
            foreach (var module in stores)
            {
                OwnMethod(nameof(IntegrateWithWolverine))
                    .MakeGenericMethod(module.Store)
                    .Invoke(null, [services]);
            }

            return services;
        }
    }

    /// <summary>One of this class's own generic registrations, to close over a module's store type.</summary>
    private static MethodInfo OwnMethod(string name) =>
        typeof(EventStoreRegistration).GetMethod(
            name,
            BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"{nameof(EventStoreRegistration)} has no {name}.");

    private static void AddStore<TStore>(
        IServiceCollection services,
        ModuleEventStore module,
        string connectionString,
        System.Reflection.Assembly application)
        where TStore : class, IDocumentStore
    {
        services.AddMartenStore<TStore>(options => module.Configure(options, connectionString, AutoCreate.None));
        services.AddKeyedScoped<MartenStagedEvents>(typeof(TStore));
        foreach (var adapter in module.Adapters)
        {
            // One instance per scope behind all of its interfaces. Every Marten aggregate store stages in the scope's one log
            // for the module's store, whatever store type it is declared over: the module's store is what it is given.
            services.AddScoped(
                adapter,
                provider =>
                {
                    var instance = ActivatorUtilities.CreateInstance(
                        provider,
                        adapter,
                        provider.GetRequiredService<TStore>());
                    if (instance is IMartenAggregateStore writer)
                    {
                        writer.StageIn(provider.GetRequiredKeyedService<MartenStagedEvents>(typeof(TStore)));
                        // Asked for only when a commit publishes: the host's messaging registers the factory, a module alone does not.
                        writer.OpenOutboxedSessionsWith(messages => provider
                            .GetRequiredService<Wolverine.Marten.Publishing.OutboxedSessionFactory<TStore>>()
                            .OpenSession(messages));
                    }

                    return instance;
                });
            foreach (var contract in adapter.GetInterfaces().Where(contract => contract.Assembly == application))
            {
                services.AddScoped(contract, provider => provider.GetRequiredService(adapter));
            }
        }
    }

    private static void IntegrateWithWolverine<TStore>(IServiceCollection services)
        where TStore : class, IDocumentStore =>
        new MartenServiceCollectionExtensions.MartenStoreExpression<TStore>(services)
            .IntegrateWithWolverine(integration => integration.SchemaName = MessageSchema);

    extension(IServiceProvider services)
    {
        /// <summary>
        /// Creates or updates the tables of one module's event store, in its service's own database: streams, events, the
        /// projections' read models and the partial indexes its announcement sweep reads through (#277), and drops those of
        /// the types no sweep reads any more (#709); <paramref name="lockTimeout"/> bounds the lock waits of both (#359). Nothing when the module has no event store.
        /// </summary>
        public async Task ApplyEventStoreSchemasAsync(
            Assembly infrastructure,
            IndexLockTimeout lockTimeout)
        {
            Ensure.That(services).IsNotNull();
            Ensure.That(infrastructure).IsNotNull();
            Ensure.That(lockTimeout).IsNotNull();

            if (ModuleEventStore.Of(infrastructure) is not { } module) return;

            var connectionString = ModuleEventStore.ConnectionString(services.GetRequiredService<IConfiguration>());
            using var store = DocumentStore.For(options => module.Configure(
                options,
                connectionString,
                AutoCreate.CreateOrUpdate));
            await store.Storage.ApplyAllConfiguredChangesToDatabaseAsync();

            // After Marten's changes, which make mt_events on a fresh database: Marten writes objects of its own after a
            // module's, so an index of the module's on its event table cannot be one of them.
            if (module.SweptEventIndexes.Count == 0 && module.RetiredSweptEventIndexes.Count == 0) return;

            // Concurrently (#337), so on a large event table the appends of replicas still running are not held up for the
            // build: outside a transaction, and without a command timeout, since the build takes as long as the table needs.
            // Its lock waits are bounded, though (#351), by the runner's setting (#359): a session left idle in a transaction
            // would otherwise hold it for good.
            var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(SweptEventIndex).FullName ?? nameof(SweptEventIndex)) ?? NullLogger.Instance;
            await using var connection = store.Storage.Database.CreateConnection();
            await connection.OpenAsync();
            await using (var boundLockWaits = new NpgsqlCommand(lockTimeout.Statement, connection))
            {
                await boundLockWaits.ExecuteNonQueryAsync();
            }

            foreach (var index in module.SweptEventIndexes)
            {
                // Nothing to drop or build, so nothing to wait for or to say: the line is there for a run that may wait.
                await using (var isValid = new NpgsqlCommand(index.IsValidQuery, connection))
                {
                    if (await isValid.ExecuteScalarAsync() is true) continue;
                }

                LogBuilding(logger, index.Name, index.Schema, lockTimeout.Value);
                await using (var isInvalid = new NpgsqlCommand(index.IsInvalidQuery, connection))
                {
                    if (await isInvalid.ExecuteScalarAsync() is true)
                    {
                        // A concurrent build that failed left it behind; "if not exists" would keep it, unused, for good.
                        await using var drop = new NpgsqlCommand(
                            index.DropStatement,
                            connection)
                        { CommandTimeout = 0 };
                        await drop.ExecuteNonQueryAsync();
                    }
                }

                await using var create = new NpgsqlCommand(index.CreateStatement, connection) { CommandTimeout = 0 };
                await create.ExecuteNonQueryAsync();
            }

            // After the builds, so a drop that times out leaves no sweep without its index.
            foreach (var index in module.RetiredSweptEventIndexes)
            {
                if (!await AnswersYesAsync(connection, index.IsValidQuery)
                    && !await AnswersYesAsync(connection, index.IsInvalidQuery))
                {
                    continue;
                }

                LogDropping(logger, index.Name, index.Schema, lockTimeout.Value);
                await using var drop = new NpgsqlCommand(index.DropStatement, connection) { CommandTimeout = 0 };
                await drop.ExecuteNonQueryAsync();
            }
        }
    }

    private static async Task<bool> AnswersYesAsync(
        NpgsqlConnection connection,
        string query)
    {
        await using var command = new NpgsqlCommand(query, connection);
        return await command.ExecuteScalarAsync() is true;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Dropping the index {Index} on {Schema}.mt_events concurrently, which no sweep reads any more: it waits for the transactions that used the table, a session idle in a transaction included, at most {LockTimeout} each, and the run fails on a lock timeout.")]
    private static partial void LogDropping(
        ILogger logger,
        string index,
        string schema,
        TimeSpan lockTimeout);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Building the index {Index} on {Schema}.mt_events concurrently: it waits for the transactions writing to the table and for every older snapshot, a session idle in a transaction included, at most {LockTimeout} each, and the run fails on a lock timeout.")]
    private static partial void LogBuilding(
        ILogger logger,
        string index,
        string schema,
        TimeSpan lockTimeout);
}
