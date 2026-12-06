using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace Aspire.Hosting;

/// <summary>
/// The confidential client <c>pharma-training-edge</c>, with which the edge asks every service for its agents at startup,
/// when it holds no user's token (src/Edge/Agents/EdgeClientToken.cs, docs/adr/0059). Its secret is one secret parameter,
/// <c>keycloak-edge-client-secret</c>: in run mode Aspire generates it once and keeps it in the AppHost's user secrets,
/// letters and digits alone, so it needs no escaping in the realm's JSON or a form body; published, it is a Key Vault secret
/// the deployment sets (docs/adr/0005). Keycloak's realm import reads it as <c>EDGE_CLIENT_SECRET</c>, and the edge as
/// <c>EdgeClient__ClientSecret</c>, beside Keycloak's internal token endpoint and the client's id. No service reads it.
/// </summary>
public static class EdgeClient
{
    /// <summary>The client's id in both realms.</summary>
    public const string ClientId = "pharma-training-edge";

    private const string SecretName = "keycloak-edge-client-secret";

    extension(IResourceBuilder<ContainerResource> keycloak)
    {
        /// <summary>Gives Keycloak's realm import the client's secret, and returns its parameter for the edge.</summary>
        public IResourceBuilder<ParameterResource> WithEdgeClient(DeploymentSecrets secrets)
        {
            ArgumentNullException.ThrowIfNull(keycloak);
            ArgumentNullException.ThrowIfNull(secrets);

            var secret = secrets.IsPublishing
                ? secrets.Secret(SecretName)
                : keycloak.ApplicationBuilder.AddParameter(
                    SecretName,
                    new GenerateParameterDefault { MinLength = 32, Special = false },
                    secret: true,
                    persist: true);
            keycloak.WithSecret("EDGE_CLIENT_SECRET", secret, secrets);
            return secret;
        }
    }

    extension(IResourceBuilder<DotnetProjectResource> edge)
    {
        /// <summary>
        /// Gives the edge Keycloak's internal token endpoint (published, Keycloak's internal URL, as for the erasure client),
        /// the client's id and its secret, under <c>EdgeClient__*</c>.
        /// </summary>
        public IResourceBuilder<DotnetProjectResource> AsEdgeClient(
            IResourceBuilder<ContainerResource> keycloak,
            IResourceBuilder<ParameterResource> secret,
            DeploymentSecrets secrets)
        {
            ArgumentNullException.ThrowIfNull(edge);
            ArgumentNullException.ThrowIfNull(keycloak);

            return edge
                .WithEnvironment(
                    "EdgeClient__TokenEndpoint",
                    ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/{AuthProxy.Realm}/protocol/openid-connect/token"))
                .WithEnvironment("EdgeClient__ClientId", ClientId)
                .WithSecret("EdgeClient__ClientSecret", secret, secrets);
        }
    }
}
