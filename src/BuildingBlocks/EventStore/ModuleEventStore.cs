using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using JasperFx;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.Configuration;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// One module's Marten store, found from its Infrastructure assembly: its own schema of the project's database (the one
/// its DbContext uses), its domain events, the projections of its Infrastructure project, run inline, and the indexes of
/// the announcement sweeps earlier releases ran (#732), which the runner drops. The host and the MigrationRunner configure
/// the store the same way; only the runner changes the schema.
/// </summary>
public sealed class ModuleEventStore
{
    private const string ConnectionStringName = "database";

    // <Module>AggregateStore.Schema, rendered from the module's name as its DbContext's schema is.
    private const string SchemaConstant = "Schema";

    // The stored names of the types a sweep of an earlier release read (#709, #732), declared by <Module>AggregateStore.
    private const string RetiredSweptEventTypesField = "RetiredSweptEventTypes";

    private readonly string schema;
    private readonly IReadOnlyList<Type> domainEvents;
    private readonly IReadOnlyList<Type> projections;

    private ModuleEventStore(
        string schema,
        Type store,
        IReadOnlyList<Type> adapters,
        IReadOnlyList<Type> domainEvents,
        IReadOnlyList<Type> projections,
        IReadOnlyList<string> retiredSweptEventTypes)
    {
        this.schema = schema;
        Store = store;
        Adapters = adapters;
        this.domainEvents = domainEvents;
        this.projections = projections;
        RetiredSweptEventIndexes = [.. retiredSweptEventTypes.Select(retired => new SweptEventIndex(schema, retired))];
    }

    /// <summary>The module's own store type, I&lt;Module&gt;EventStore in its Infrastructure project, which the host registers the store under.</summary>
    public Type Store { get; }

    /// <summary>
    /// The module's classes over its store: those with a constructor taking its store (I&lt;Module&gt;EventStore or an
    /// <see cref="IDocumentStore"/>), whatever else it takes (the container supplies the rest).
    /// </summary>
    public IReadOnlyList<Type> Adapters { get; }

    /// <summary>The index of each event type a sweep once read and none does any more (#709, #732), which the runner drops.</summary>
    public IReadOnlyList<SweptEventIndex> RetiredSweptEventIndexes { get; }

    /// <summary>The module's event store, or null when its Infrastructure project has no adapter over one.</summary>
    public static ModuleEventStore? Of(Assembly infrastructure)
    {
        Ensure.That(infrastructure).IsNotNull();

        var types = infrastructure.GetTypes();
        var adapters = types
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && type.GetConstructors().Any(constructor => constructor.GetParameters().Any(parameter => typeof(IDocumentStore).IsAssignableFrom(parameter.ParameterType))))
            .ToList();
        if (adapters.Count == 0) return null;

        // Its saves would bypass the unit of work's transaction: no commit reads what it stores or stages.
        var bypassing = adapters.FirstOrDefault(adapter => typeof(IAggregateStore).IsAssignableFrom(adapter)
            && !typeof(IMartenAggregateStore).IsAssignableFrom(adapter));
        if (bypassing is not null)
        {
            throw new InvalidOperationException(
                $"{bypassing.Name} implements IAggregateStore over the module's Marten store without deriving from MartenAggregateStore: its saves would not commit with the module's unit of work. Derive it from MartenAggregateStore<TStore>.");
        }

        // <Namespace>.Modules.<Module>.Infrastructure: the module's Domain assembly follows from the name.
        var name = infrastructure.GetName().Name ?? throw new InvalidOperationException($"{infrastructure} has no name.");
        var store = types.SingleOrDefault(type => type.IsInterface && typeof(IDocumentStore).IsAssignableFrom(type))
            ?? throw new InvalidOperationException($"{name} has no interface deriving from IDocumentStore (I<Module>EventStore) to register the module's store under.");
        var domain = Assembly.Load(name[..name.LastIndexOf('.')] + ".Domain");
        var schema = adapters
            .Select(adapter => adapter.GetField(
                SchemaConstant,
                BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue())
            .OfType<string>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"{name} has no adapter declaring the module's schema ({SchemaConstant}).");
        var domainEvents = domain.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IDomainEvent).IsAssignableFrom(type))
            .ToList();
        var projections = types
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IProjectionSource<IDocumentOperations, IQuerySession>).IsAssignableFrom(type))
            .ToList();

        var retiredSweptEventTypes = adapters
            .Select(adapter => adapter.GetField(
                RetiredSweptEventTypesField,
                BindingFlags.Public | BindingFlags.Static)?.GetValue(null))
            .OfType<IReadOnlyList<string>>()
            .SelectMany(retired => retired)
            .ToList();

        return new ModuleEventStore(
            schema,
            store,
            adapters,
            domainEvents,
            projections,
            retiredSweptEventTypes);
    }

    public static string ConnectionString(IConfiguration configuration)
    {
        Ensure.That(configuration).IsNotNull();

        return configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is missing; Aspire provides it.");
    }

    /// <param name="schemaChanges">AutoCreate.None in the application; the MigrationRunner passes CreateOrUpdate.</param>
    public void Configure(
        StoreOptions options,
        string connectionString,
        AutoCreate schemaChanges)
    {
        Ensure.That(options).IsNotNull();

        // The host's one data source, the pool EF Core and the rest share; the store does not own it.
        options.Connection(DatabaseDataSource.For(connectionString));
        options.DatabaseSchemaName = schema;
        options.Events.DatabaseSchemaName = schema;
        options.UseSystemTextJsonForSerialization(configure: json =>
        {
            // A null for a value object that is not nullable, or a constructor member missing from the JSON, fails instead of skipping From.
            json.RespectNullableAnnotations = true;
            json.RespectRequiredConstructorParameters = true;
            json.Converters.Add(new ValueObjectJsonConverterFactory());
        });
        options.AutoCreateSchemaObjects = schemaChanges;
        options.Events.AddEventTypes(domainEvents);
        foreach (var index in RetiredSweptEventIndexes)
        {
            // Not Marten's own: an earlier release's runner made it, and this one's drops it. Marten's migrations must not:
            // their plain drop holds up every read and append of the event table while it waits (#709).
            options.Events.IgnoreIndex(index.Name);
        }

        foreach (var projection in projections)
        {
            var source = Activator.CreateInstance(projection) as IProjectionSource<IDocumentOperations, IQuerySession>
                ?? throw new InvalidOperationException($"{projection} cannot be created as a projection.");
            options.Projections.Add(source, ProjectionLifecycle.Inline);
        }
    }
}
