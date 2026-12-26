using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Azure.Provisioning;
using Azure.Provisioning.AppContainers;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.Resources;

namespace Aspire.Hosting;

/// <summary>
/// Each module's migrations run before its service, in its database alone (decisions B9 and OQ1 on #114, docs/adr/0005).
/// In run mode every service waits for the completion of a MigrationRunner project of its own, <c>&lt;module&gt;-migrations</c>,
/// as it always did. Published, the MigrationRunner is one image, pushed as the Container Apps job <c>migrations</c>, which
/// has a manual trigger, no secrets and no identity of its own, and which nobody starts: it runs as each service's init
/// container <c>migrations</c> instead, on every new replica, before the service's own container. The init container reads
/// the module's administrator connection string as a Key Vault reference resolved by a second identity of the app's,
/// <c>&lt;module&gt;-migrations-identity</c>, whose lifecycle is <c>None</c>: no container, init or main, may get a token for
/// it, and the service's own identity (lifecycle <c>Main</c>) is never granted that secret for it. It reads the connection
/// string the service logs in with too, the module role's (<see cref="Databases.RoleConnectionString"/>), as
/// <c>ConnectionStrings__application</c>, and creates or updates that role after the migrations. Nothing here is listed
/// per module: the AppHost's loop over the services calls <see cref="RunsMigrationsFirst"/> for each. Published, Keycloak
/// runs the same image as its init container in the role-only mode (<see cref="EnsuresOwnedSchemaFirst"/>,
/// <c>Migrations__OwnedSchema</c> and no module), which ensures <c>keycloak_app</c> and the schema it owns (Q2 on #114).
/// </summary>
public static class Migrations
{
    private const string Name = "migrations";

    // The MigrationRunner, relative to the AppHost's directory; Aspire builds it before it runs it.
    private const string ProjectPath = "../MigrationRunner/MigrationRunner.csproj";

    private const string ModuleVariable = "Migrations__Module";

    // The schema a role-only run makes its role the owner of (MigrationRun.OwnedSchemaSetting).
    private const string OwnedSchemaVariable = "Migrations__OwnedSchema";

    private const string AdministratorVariable = "ConnectionStrings__database";

    // The connection string the service logs in with, whose role the runner creates and grants.
    private const string ApplicationVariable = "ConnectionStrings__application";

    extension(IDistributedApplicationBuilder builder)
    {
        /// <summary>Published, the <c>migrations</c> job that carries the MigrationRunner's image; nothing in run mode.</summary>
        public IResourceBuilder<DotnetProjectResource>? AddMigrations()
        {
            ArgumentNullException.ThrowIfNull(builder);

            if (!builder.ExecutionContext.IsPublishMode) return null;

            // No reference and no environment of its own: no secret, no Key Vault reference and no identity besides the
            // registry's, which pulls the image. Its only purpose is that the image is built and pushed.
            return builder.AddDotnetProject(Name, ProjectPath)
                .PublishAsAzureContainerAppJob((_, job) =>
                {
                    job.Configuration.TriggerType = ContainerAppJobTriggerType.Manual;
                    job.Configuration.ManualTriggerConfig = new JobConfigurationManualTriggerConfig { Parallelism = 1, ReplicaCompletionCount = 1 };
                    job.Configuration.ReplicaRetryLimit = 0;
                    job.Configuration.ReplicaTimeout = 1800;
                });
        }
    }

    extension(IResourceBuilder<DotnetProjectResource> service)
    {
        /// <summary>
        /// Runs <paramref name="module"/>'s migrations in <paramref name="database"/> before <paramref name="service"/>: in run
        /// mode as a project the service waits for, published as the service's init container running
        /// <paramref name="migrations"/>' image.
        /// </summary>
        public IResourceBuilder<DotnetProjectResource> RunsMigrationsFirst(
            string module,
            IResourceBuilder<IResourceWithConnectionString> database,
            IResourceBuilder<DotnetProjectResource>? migrations,
            DeploymentSecrets secrets)
        {
            ArgumentNullException.ThrowIfNull(service);
            ArgumentException.ThrowIfNullOrWhiteSpace(module);
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(secrets);

            if (!service.ApplicationBuilder.ExecutionContext.IsPublishMode)
            {
                var runner = service.ApplicationBuilder.AddDotnetProject($"{module}-migrations", ProjectPath)
                    .WithConnectionStringsOnly(secrets)
                    .WithReference(database, "database")
                    .WithEnvironment(ModuleVariable, module)
                    .WaitFor(database);
                return service.WaitForCompletion(runner);
            }

            if (migrations is null)
            {
                throw new InvalidOperationException($"Published, {service.Resource.Name}'s migrations run as its init container from the migrations job's image; pass the job AddMigrations returned.");
            }

            return service.RunsInitContainer(migrations, database, secrets, ModuleVariable, module);
        }
    }

    extension(IResourceBuilder<ContainerResource> app)
    {
        /// <summary>
        /// Published, ensures the role <paramref name="app"/> logs in to <paramref name="database"/> as, and the schema it owns
        /// there, <paramref name="schema"/>, before <paramref name="app"/> starts: <paramref name="migrations"/>' image as its
        /// init container in the role-only mode. In run mode nothing: Keycloak keeps its data on its own volume.
        /// </summary>
        public IResourceBuilder<ContainerResource> EnsuresOwnedSchemaFirst(
            string schema,
            IResourceBuilder<IResourceWithConnectionString> database,
            IResourceBuilder<DotnetProjectResource>? migrations,
            DeploymentSecrets secrets)
        {
            ArgumentNullException.ThrowIfNull(app);
            ArgumentException.ThrowIfNullOrWhiteSpace(schema);
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(secrets);

            if (!app.ApplicationBuilder.ExecutionContext.IsPublishMode) return app;

            if (migrations is null)
            {
                throw new InvalidOperationException($"Published, {app.Resource.Name}'s role is ensured by its init container from the migrations job's image; pass the job AddMigrations returned.");
            }

            return app.RunsInitContainer(migrations, database, secrets, OwnedSchemaVariable, schema);
        }
    }

    extension<T>(IResourceBuilder<T> app)
        where T : IComputeResource, IResourceWithWaitSupport
    {
        /// <summary>
        /// The init container <c>migrations</c> of a published app, a project or a container: <paramref name="migrations"/>'
        /// image, with the database's administrator and role connection strings under the app's migrations identity and
        /// <paramref name="mode"/> set to <paramref name="value"/>.
        /// </summary>
        private IResourceBuilder<T> RunsInitContainer(
            IResourceBuilder<DotnetProjectResource> migrations,
            IResourceBuilder<IResourceWithConnectionString> database,
            DeploymentSecrets secrets,
            string mode,
            string value)
        {
            var own = app.IdentityOf();
            var environment = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                [mode] = value,
                [AdministratorVariable] = AdministratorSecret(database.Resource),
                [ApplicationVariable] = Databases.RoleConnectionString(database, secrets),
            };
            var init = new InitContainerAnnotation(
                Name,
                migrations.Resource,
                app.AdditionalIdentity(Name),
                environment);
            // Container Apps ignores waits; the publish pipeline orders the app's deployment after the job's image is pushed.
            // As PublishAsAzureContainerApp would, for a project or a container alike.
            var customization = new AzureContainerAppCustomizationAnnotation((infrastructure, containerApp) => AddInitContainer(
                infrastructure,
                containerApp,
                init,
                own));
            return app.WithAnnotation(init)
                .WaitFor(migrations)
                .WithAnnotation(customization);
        }
    }

    /// <summary>
    /// The Key Vault secret that holds the database's connection string as the Flexible Server writes it, with the
    /// administrator's login, taken from the connection string itself rather than spelled after Aspire's naming.
    /// </summary>
    private static IAzureKeyVaultSecretReference AdministratorSecret(IResourceWithConnectionString database)
    {
        List<IAzureKeyVaultSecretReference> secrets = [];
        Collect(database.ConnectionStringExpression, secrets, [with(ReferenceEqualityComparer.Instance)]);
        return secrets.Distinct().ToList() is [var secret]
            ? secret
            : throw new InvalidOperationException($"{database.Name}'s connection string should be one Key Vault secret once published; it holds {secrets.Count}.");
    }

    private static void Collect(
        object? value,
        List<IAzureKeyVaultSecretReference> secrets,
        HashSet<object> seen)
    {
        if (value is null || !seen.Add(value)) return;

        switch (value)
        {
            case IAzureKeyVaultSecretReference secret:
                secrets.Add(secret);
                break;
            case ConnectionStringReference reference:
                Collect(reference.Resource.ConnectionStringExpression, secrets, seen);
                break;
            case IResourceWithConnectionString resource:
                Collect(resource.ConnectionStringExpression, secrets, seen);
                break;
            case ReferenceExpression expression:
                foreach (var provider in expression.ValueProviders)
                {
                    Collect(provider, secrets, seen);
                }

                break;
        }
    }

    /// <summary>
    /// Appends the init container to the app Aspire built: its image, its environment, a secret per Key Vault reference
    /// resolved by the init container's identity, and the identities' lifecycles. Its environment never reaches the main
    /// container, which <c>WithEnvironment</c> would give it.
    /// </summary>
    private static void AddInitContainer(
        AzureResourceInfrastructure infrastructure,
        ContainerApp app,
        InitContainerAnnotation init,
        AzureUserAssignedIdentityResource own)
    {
        var image = new ContainerImageReference(init.Image).AsProvisioningParameter(
            infrastructure,
            $"{Infrastructure.NormalizeBicepIdentifier(init.Image.Name)}_containerimage");
        BicepValue<string> identity = init.Identity.Id.AsProvisioningParameter(infrastructure);
        BicepValue<string> ownIdentity = own.Id.AsProvisioningParameter(infrastructure);

        var container = new ContainerAppInitContainer { Name = init.Name, Image = image };
        foreach (var (name, value) in init.Environment)
        {
            switch (value)
            {
                case string text:
                    container.Env.Add(new ContainerAppEnvironmentVariable { Name = name, Value = text });
                    break;
                case IAzureKeyVaultSecretReference secret:
                    var secretName = $"{init.Name}-{name.Replace('_', '-').ToLowerInvariant()}";
                    var writable = new ContainerAppWritableSecret
                    {
                        Name = secretName,
                        KeyVaultUri = secret.AsKeyVaultSecret(infrastructure).Properties.SecretUri,
                        Identity = identity,
                    };
                    app.Configuration.Secrets.Add(writable);
                    container.Env.Add(new ContainerAppEnvironmentVariable { Name = name, SecretRef = secretName });
                    break;
                default:
                    throw new InvalidOperationException($"{app.BicepIdentifier}'s init container {init.Name} is given {name} as a {value.GetType().Name}; only text and Key Vault secrets are written.");
            }
        }

        app.Template.InitContainers.Add(container);
        app.Identity.UserAssignedIdentities[BicepFunction.Interpolate($"{identity}").Compile().ToString()] = new UserAssignedIdentityDetails();
        // The platform resolves the init container's Key Vault references with its identity; no container may get a token
        // for it. The service's own identity serves its main container alone.
        app.Configuration.IdentitySettings.Add(new ContainerAppIdentitySettings { Identity = identity, Lifecycle = ContainerAppIdentitySettingsLifeCycle.None });
        app.Configuration.IdentitySettings.Add(new ContainerAppIdentitySettings { Identity = ownIdentity, Lifecycle = ContainerAppIdentitySettingsLifeCycle.Main });
    }
}
