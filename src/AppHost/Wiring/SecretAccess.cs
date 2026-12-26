using System.Globalization;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.Expressions;
using Azure.Provisioning.KeyVault;

namespace Aspire.Hosting;

/// <summary>
/// Published, every app reads the Key Vault secrets it references and no others (docs/adr/0005): its identity is a Key
/// Vault Secrets User on each of those secrets, never on the vault, in one Bicep module per app,
/// <c>&lt;app&gt;-roles-secrets</c>. Which secrets an app references is read from its environment and its arguments when
/// the AppHost starts publishing, once the model is final, so a secret or an app added anywhere in the AppHost, before or
/// after the grants are registered, is granted, and nothing is listed by hand. A secret another resource writes into the
/// vault (the Flexible Server its connection strings) is granted once that resource is deployed: the module takes the
/// writer's name, so main.bicep deploys it after the writer. Each app is deployed on its own and takes the module's output
/// <c>grants</c> as a parameter, so it starts only once its identity may read what it references. An init container that
/// reads secrets under an identity of its own (<see cref="InitContainerAnnotation"/>) has that identity granted those
/// secrets alone, in a module of its own, <c>&lt;app&gt;-&lt;init container&gt;-roles-secrets</c>, whose output the app
/// takes as well.
/// </summary>
public static class SecretAccess
{
    private const string VaultName = "secrets_outputs_name";

    // The output of an app's <app>-roles-secrets module the app takes, so its deployment waits for the grants.
    private const string GrantsOutput = "grants";

    // The tag the app carries it under: how many secrets its identity was granted.
    private const string GrantsTag = "key-vault-secrets-granted";

    extension(DeploymentSecrets secrets)
    {
        /// <summary>
        /// Grants each app the secrets it references, computed when publishing starts from the final model; call it once,
        /// anywhere after <see cref="DeploymentSecrets.For"/>. A second call adds nothing.
        /// </summary>
        public Task GrantEachAppTheSecretsItReadsAsync(
            IDistributedApplicationBuilder builder,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(secrets);
            ArgumentNullException.ThrowIfNull(builder);
            cancellationToken.ThrowIfCancellationRequested();

            if (!secrets.IsPublishing || !secrets.RegisterGrants()) return Task.CompletedTask;

            // Subscribed on the builder, so it runs before the Container Apps environment turns each app into its Bicep.
            builder.Eventing.Subscribe<BeforeStartEvent>((@event, token) => GrantAsync(secrets, builder, token));
            return Task.CompletedTask;
        }
    }

    private static async Task GrantAsync(
        DeploymentSecrets secrets,
        IDistributedApplicationBuilder builder,
        CancellationToken cancellationToken)
    {
        var vault = secrets.Vault.Resource;
        foreach (var app in builder.Resources.OfType<IComputeResource>().ToList())
        {
            var names = await SecretsReadByAsync(app, vault, builder.ExecutionContext, cancellationToken);
            if (names.Count > 0)
            {
                var identity = builder.CreateResourceBuilder(app).IdentityOf();
                AddGrants(builder, app, app.Name, app.Name, identity, names, vault, GrantsTag);
            }

            // An init container reads its secrets under an identity of its own (Migrations), held to those alone, in a
            // module of its own, <app>-<init container>-roles-secrets, which the app waits for too.
            foreach (var init in app.Annotations.OfType<InitContainerAnnotation>().ToList())
            {
                SortedDictionary<string, IResource?> read = [with(StringComparer.Ordinal)];
                HashSet<object> seen = [with(ReferenceEqualityComparer.Instance)];
                foreach (var value in init.Environment.Values)
                {
                    Collect(value, vault, read, seen);
                }

                if (read.Count > 0)
                {
                    AddGrants(
                        builder,
                        app,
                        $"{app.Name}-{init.Name}",
                        $"{app.Name}'s init container {init.Name}",
                        init.Identity,
                        read,
                        vault,
                        $"{GrantsTag}-{init.Name}");
                }
            }
        }
    }

    /// <summary>
    /// The module <c>&lt;<paramref name="name"/>&gt;-roles-secrets</c>, which grants <paramref name="identity"/> each secret
    /// in <paramref name="names"/>, and the app's tag that takes its output, so the app deploys after it.
    /// </summary>
    private static void AddGrants(
        IDistributedApplicationBuilder builder,
        IComputeResource app,
        string name,
        string reader,
        AzureUserAssignedIdentityResource identity,
        IReadOnlyDictionary<string, IResource?> names,
        AzureKeyVaultResource vault,
        string tag)
    {
        // Added as a resource alone: AddAzureInfrastructure would register Azure provisioning again, which the Key Vault
        // has done, and the services cannot change once the model is built.
        var grants = builder.AddResource(new AzureProvisioningResource(
            $"{name}-roles-secrets",
            infrastructure => Grant(infrastructure, reader, names)))
            .WithParameter(RoleAssignments.PrincipalId, identity.PrincipalId)
            .WithParameter(VaultName, vault.NameOutputReference);
        foreach (var writer in names.Values.OfType<AzureBicepResource>().Distinct())
        {
            grants.WithParameter(WriterName(writer), new BicepOutputReference("name", writer));
        }

        var granted = new BicepOutputReference(GrantsOutput, grants.Resource);
        // As PublishAsAzureContainerApp would, for a project, a container or an executable alike.
        app.Annotations.Add(new AzureContainerAppCustomizationAnnotation((infrastructure, containerApp) =>
            containerApp.Tags[tag] = granted.AsProvisioningParameter(infrastructure)));
    }

    /// <summary>
    /// The vault's secrets an app's environment or arguments refer to, directly or inside a connection string, by name, each
    /// with the resource that writes it into the vault where that is not the vault itself.
    /// </summary>
    private static async Task<IReadOnlyDictionary<string, IResource?>> SecretsReadByAsync(
        IComputeResource app,
        AzureKeyVaultResource vault,
        DistributedApplicationExecutionContext executionContext,
        CancellationToken cancellationToken)
    {
        SortedDictionary<string, IResource?> names = [with(StringComparer.Ordinal)];
        List<object> values = [];
        if (app is IResourceWithEnvironment withEnvironment && withEnvironment.TryGetEnvironmentVariables(out var environmentCallbacks))
        {
            Dictionary<string, object> environment = [];
            var context = new EnvironmentCallbackContext(
                executionContext,
                withEnvironment,
                environment,
                cancellationToken);
            foreach (var callback in environmentCallbacks)
            {
                await callback.Callback(context);
            }

            values.AddRange(environment.Values);
        }

        if (app.TryGetAnnotationsOfType<CommandLineArgsCallbackAnnotation>(out var argumentCallbacks))
        {
            List<object> arguments = [];
            var context = new CommandLineArgsCallbackContext(
                arguments,
                app,
                cancellationToken)
            { ExecutionContext = executionContext };
            foreach (var callback in argumentCallbacks)
            {
                await callback.Callback(context);
            }

            values.AddRange(arguments);
        }

        HashSet<object> seen = [with(ReferenceEqualityComparer.Instance)];
        foreach (var value in values)
        {
            Collect(value, vault, names, seen);
        }

        return names;
    }

    private static void Collect(
        object? value,
        AzureKeyVaultResource vault,
        SortedDictionary<string, IResource?> names,
        HashSet<object> seen)
    {
        if (value is null || !seen.Add(value)) return;

        switch (value)
        {
            case IAzureKeyVaultSecretReference secret:
                if (ReferenceEquals(secret.Resource, vault))
                {
                    names[secret.SecretName] = ReferenceEquals(secret.SecretOwner, vault) ? null : secret.SecretOwner;
                }

                break;
            case ConnectionStringReference reference:
                Collect(reference.Resource.ConnectionStringExpression, vault, names, seen);
                break;
            case IResourceWithConnectionString resource:
                Collect(resource.ConnectionStringExpression, vault, names, seen);
                break;
            case ReferenceExpression expression:
                foreach (var provider in expression.ValueProviders)
                {
                    Collect(provider, vault, names, seen);
                }

                break;
        }
    }

    private static void Grant(
        AzureResourceInfrastructure infrastructure,
        string reader,
        IReadOnlyDictionary<string, IResource?> names)
    {
        var principalId = new ProvisioningParameter(RoleAssignments.PrincipalId, typeof(string));
        var vaultName = new ProvisioningParameter(VaultName, typeof(string));
        infrastructure.Add(principalId);
        infrastructure.Add(vaultName);

        var vault = KeyVaultService.FromExisting("secrets");
        vault.Name = vaultName;
        infrastructure.Add(vault);

        Dictionary<IResource, ProvisioningParameter> writers = [];
        foreach (var (name, writer) in names)
        {
            var secret = KeyVaultSecret.FromExisting(Infrastructure.NormalizeBicepIdentifier($"secret_{name}"));
            secret.Name = name;
            secret.Parent = vault;
            infrastructure.Add(secret);
            var grant = RoleAssignments.Grant(
                secret,
                secret.Id,
                KeyVaultBuiltInRole.GetBuiltInRoleName(KeyVaultBuiltInRole.KeyVaultSecretsUser),
                KeyVaultBuiltInRole.KeyVaultSecretsUser.ToString(),
                principalId);
            if (writer is AzureBicepResource)
            {
                if (!writers.TryGetValue(writer, out var writerName))
                {
                    writerName = new ProvisioningParameter(WriterName(writer), typeof(string));
                    infrastructure.Add(writerName);
                    writers.Add(writer, writerName);
                }

                // The writer's name, which only its deployment outputs, orders this assignment after the secret exists.
                BicepExpression[] description =
                [
                    new StringLiteralExpression($"{reader} reads {name}, which "),
                    new IdentifierExpression(writerName.BicepIdentifier),
                    new StringLiteralExpression(" writes"),
                ];
                grant.Description = new InterpolatedStringExpression(description);
            }

            infrastructure.Add(grant);
        }

        // Read by the app's own deployment, which therefore waits for this module.
        var grants = new ProvisioningOutput(
            GrantsOutput,
            typeof(string))
        { Value = names.Count.ToString(CultureInfo.InvariantCulture) };
        infrastructure.Add(grants);
    }

    private static string WriterName(IResource writer) => Infrastructure.NormalizeBicepIdentifier($"{writer.Name}_outputs_name");
}
