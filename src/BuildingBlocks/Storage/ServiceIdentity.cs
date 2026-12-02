using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>
/// The service's own managed identity, which a published service reads and signs for its container under (docs/adr/0002)
/// and reaches messaging's namespace with (docs/adr/0053): the user-assigned identity whose client id the AppHost passes as
/// <c>AZURE_CLIENT_ID</c>. Nothing else is tried: no developer sign-in, no environment credentials.
/// </summary>
public static class ServiceIdentity
{
    private const string ClientIdKey = "AZURE_CLIENT_ID";

    /// <summary>The identity the service's blob container is reached with.</summary>
    public static TokenCredential Credential(IConfiguration configuration) =>
        Credential(
            configuration,
            $"ConnectionStrings:{ModuleBlobContainer.ConnectionStringName} has no {ModuleBlobContainer.AccountKeyKey}, and {ClientIdKey} names no managed identity to sign and read keyless with. Published, the AppHost gives every service the client id of its own identity; in run mode the connection string has Azurite's account key (docs/adr/0002).");

    /// <summary>The identity, or a failure that says, in <paramref name="withoutIdentity"/>, why the service needs it.</summary>
    public static TokenCredential Credential(IConfiguration configuration, string withoutIdentity)
    {
        Ensure.That(configuration).IsNotNull();
        Ensure.That(withoutIdentity).IsNotNullOrWhiteSpace();

        var clientId = configuration[ClientIdKey];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException(withoutIdentity);
        }

        return new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));
    }
}
