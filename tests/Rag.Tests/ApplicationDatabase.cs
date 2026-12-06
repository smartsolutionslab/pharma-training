using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

[assembly: AssemblyFixture(typeof(SmartSolutionsLab.PharmaTraining.Rag.Tests.ApplicationDatabase))]

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// The AppHost's database server alone, on an empty container, started once per test run, with a database of the tests'
/// own on it and every service's database, migrated by the service's own MigrationRunner run as before the service starts,
/// so every module's vector table exists in its service's database. Nothing else runs: no service, no model.
/// </summary>
public sealed class ApplicationDatabase : IAsyncLifetime
{
    private const string MigrationRun = "-migrations";

    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, string> serviceDatabases = [];

    private DistributedApplication? app;

    private string? connectionString;

    public string ConnectionString => connectionString ?? throw new InvalidOperationException("The database has not started.");

    /// <summary>Each service's own database by its module's name, as the AppHost names it.</summary>
    public IReadOnlyDictionary<string, string> ServiceDatabases => serviceDatabases;

    public async ValueTask InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(StartupTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);

        var postgres = builder.Resources.OfType<PostgresServerResource>().Single();
        builder.CreateResourceBuilder(postgres).AddDatabase("database");
        // The AppHost adds each run with AddDotnetProject, so it is found by its name, <module>-migrations, not its type.
        var migrationRuns = builder.Resources
            .Where(resource => resource.Name.EndsWith(MigrationRun, StringComparison.Ordinal))
            .Select(resource => resource.Name)
            .ToList();
        HashSet<IResource> database =
        [
            postgres,
            postgres.PasswordParameter,
            .. builder.Resources.OfType<PostgresDatabaseResource>(),
            .. builder.Resources.Where(resource => migrationRuns.Contains(resource.Name)),
        ];
        if (postgres.UserNameParameter is { } user)
        {
            database.Add(user);
        }

        // And whatever the runs wait for, such as the build every project added with AddDotnetProject waits for.
        var waitedFor = new Queue<IResource>(database);
        while (waitedFor.TryDequeue(out var resource))
        {
            foreach (var wait in resource.Annotations.OfType<WaitAnnotation>())
            {
                if (database.Add(wait.Resource))
                {
                    waitedFor.Enqueue(wait.Resource);
                }
            }
        }

        foreach (var resource in builder.Resources.Where(resource => !database.Contains(resource)).ToList())
        {
            builder.Resources.Remove(resource);
        }

        // Tests start from an empty container: never a developer's data, never a password a volume remembers. The container
        // ends with the run, never a developer's persistent one, which run mode keeps between runs (ContainerLifetimes).
        foreach (var resource in builder.Resources)
        {
            foreach (var volume in resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Type == ContainerMountType.Volume).ToList())
            {
                resource.Annotations.Remove(volume);
            }

            foreach (var lifetime in resource.Annotations.OfType<ContainerLifetimeAnnotation>().ToList())
            {
                resource.Annotations.Remove(lifetime);
            }
        }

        app = await builder.BuildAsync(timeout.Token);
        await app.StartAsync(timeout.Token);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("database", timeout.Token);
        foreach (var migrationRun in migrationRuns)
        {
            var finished = await app.ResourceNotifications.WaitForResourceAsync(
                migrationRun,
                resourceEvent => KnownResourceStates.TerminalStates.Contains(resourceEvent.Snapshot.State?.Text),
                timeout.Token);
            if (finished.Snapshot.ExitCode != 0)
            {
                throw new InvalidOperationException($"The MigrationRunner run {migrationRun} ended {finished.Snapshot.State?.Text} with exit code {finished.Snapshot.ExitCode}.");
            }

            var module = migrationRun[..^MigrationRun.Length];
            serviceDatabases[module] = await app.GetConnectionStringAsync($"{module}-database", timeout.Token)
                ?? throw new InvalidOperationException($"The database of the service {module} has no connection string.");
        }

        connectionString = await app.GetConnectionStringAsync("database", timeout.Token)
            ?? throw new InvalidOperationException("The tests' database has no connection string.");
    }

    public async ValueTask DisposeAsync()
    {
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }
}
