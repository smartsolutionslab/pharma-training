namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// The partial index on the stored time of one type of a module's events, <c>mt_events(timestamp) where type = '…'</c>,
/// that an announcement sweep of an earlier release read through (#277, docs/adr/0016). No sweep is left (#732), so the
/// MigrationRunner only drops it, right after Marten's own changes
/// (<see cref="Microsoft.Extensions.DependencyInjection.EventStoreRegistration.ApplyEventStoreSchemasAsync"/>), and the
/// module's store tells Marten to leave it alone (<see cref="ModuleEventStore"/>). It is dropped concurrently (#709): a
/// plain drop waits for every transaction that read <c>mt_events</c>, and each later read and append waits behind it. The
/// drop's lock waits are bounded by the runner's setting <see cref="IndexLockTimeout"/> (#351, #359).
/// </summary>
public sealed class SweptEventIndex
{
    public SweptEventIndex(
        string schema,
        string storedType)
    {
        // Both are written into the statements below.
        Ensure.That(schema).IsNotNullOrWhiteSpace().Satisfies(IsIdentifier, "A schema is a lower-case SQL identifier.");
        Ensure.That(storedType).IsNotNullOrWhiteSpace().Satisfies(
            IsIdentifier,
            "Marten's stored type name is a lower-case SQL identifier.");

        Schema = schema;
        Name = NameOf(storedType);
        IsValidQuery = $"""
            select exists (select 1
                             from pg_catalog.pg_index i
                             join pg_catalog.pg_class c on c.oid = i.indexrelid
                             join pg_catalog.pg_namespace n on n.oid = c.relnamespace
                            where n.nspname = '{schema}' and c.relname = '{Name}' and i.indisvalid)
            """;
        IsInvalidQuery = $"""
            select exists (select 1
                             from pg_catalog.pg_index i
                             join pg_catalog.pg_class c on c.oid = i.indexrelid
                             join pg_catalog.pg_namespace n on n.oid = c.relnamespace
                            where n.nspname = '{schema}' and c.relname = '{Name}' and not i.indisvalid)
            """;
        DropStatement = $"drop index concurrently if exists {schema}.{Name}";
    }

    /// <summary>The schema of the module's event store, which holds <c>mt_events</c>.</summary>
    public string Schema { get; }

    public string Name { get; }

    /// <summary>Answers whether an index of this name exists and is valid.</summary>
    public string IsValidQuery { get; }

    /// <summary>Answers whether an index of this name exists and is invalid, as an earlier release's concurrent build that failed leaves it.</summary>
    public string IsInvalidQuery { get; }

    /// <summary>Drops the index without stopping the writers of <c>mt_events</c>, outside a transaction.</summary>
    public string DropStatement { get; }

    /// <summary>The index's name for the events of <paramref name="storedType"/>.</summary>
    public static string NameOf(string storedType) => $"ix_mt_events_{storedType}_timestamp";

    private static bool IsIdentifier(string name) =>
        name.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') && name[0] is not (>= '0' and <= '9');
}
