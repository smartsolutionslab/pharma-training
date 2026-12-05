using Aspire.Hosting.ApplicationModel;
using Azure.Provisioning.AppContainers;

namespace Aspire.Hosting;

/// <summary>
/// Where the published AppHost runs: one Azure Container Apps environment, <c>aca</c>, in publish mode alone
/// (docs/adr/0005). Staging's has the Aspire dashboard (ADR 0048), a component of the environment that only someone Azure
/// signs in and who holds a role on the environment opens; production's has none, since its logs and traces hold real
/// people's data, and they stay in Log Analytics. Traffic between its apps is encrypted (peer traffic encryption), since Keycloak's
/// tokens, the broker's messages and the services' answers cross it. It is declared with API version 2025-07-01, which has
/// that setting, whatever version Aspire would write. No region is named here; the deployment chooses it.
/// </summary>
public static class ContainerAppsEnvironment
{
    private const string Name = "aca";

    private const string ApiVersion = "2025-07-01";

    extension(IDistributedApplicationBuilder builder)
    {
        public IDistributedApplicationBuilder AddContainerAppsEnvironment()
        {
            ArgumentNullException.ThrowIfNull(builder);

            if (builder.ExecutionContext.IsPublishMode)
            {
                builder.AddAzureContainerAppEnvironment(Name)
                    .WithDashboard(builder.Environment.EnvironmentName == DatabaseServerSize.Staging)
                    .ConfigureInfrastructure(infrastructure =>
                    {
                        var environment = infrastructure.GetProvisionableResources().OfType<ContainerAppManagedEnvironment>().Single();
                        environment.ResourceVersion = ApiVersion;
                        environment.PeerTrafficEncryptionIsEnabled = true;
                        // In a virtual network of its own, reaching the database server and the Key Vault privately (#149).
                        PrivateNetwork.InjectInto(infrastructure, environment);
                    });
            }

            return builder;
        }
    }

    extension<T>(IResourceBuilder<T> container)
        where T : ContainerResource
    {
        /// <summary>
        /// A container that must never run twice at once (the broker, Keycloak with its caches): its Container App keeps one
        /// replica, never more. Every Container App keeps at least one, so nothing scales to zero.
        /// </summary>
        public IResourceBuilder<T> WithSingleReplica()
        {
            ArgumentNullException.ThrowIfNull(container);

            return container.PublishAsAzureContainerApp((_, app) =>
            {
                app.Template.Scale.MinReplicas = 1;
                app.Template.Scale.MaxReplicas = 1;
            });
        }
    }
}
