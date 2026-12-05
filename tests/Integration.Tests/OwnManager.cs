namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The manager of a fresh pharmacy, signed in as a throwaway realm user of the test's own (#540). Other tests issue the
/// shared <c>developer</c> certificates at the current instant too, and an export whose period reaches today holds every
/// member's certificate, the manager's own included: with <c>developer</c> as its manager it would race them. Nothing else
/// issues this user a certificate. Disposing it deletes the user.
/// </summary>
public sealed class OwnManager : IAsyncDisposable
{
    private readonly KeycloakAdmin keycloak;
    private readonly Guid user;

    private OwnManager(
        KeycloakAdmin keycloak,
        Guid user,
        HttpClient client,
        Guid pharmacy)
    {
        this.keycloak = keycloak;
        this.user = user;
        Client = client;
        Pharmacy = pharmacy;
    }

    /// <summary>The manager's client, signed in.</summary>
    public HttpClient Client { get; }

    /// <summary>The fresh pharmacy the user manages from now on.</summary>
    public Guid Pharmacy { get; }

    public static async Task<OwnManager> StartAsync(
        AspireFixture aspire,
        CancellationToken cancellationToken)
    {
        var keycloak = new KeycloakAdmin(aspire);
        var name = $"export-manager-{Guid.CreateVersion7():N}@example.com";
        var user = await keycloak.CreateUserAsync(name, emailVerified: true, cancellationToken);
        HttpClient? client = null;
        try
        {
            await keycloak.SetPasswordAsync(user, name, cancellationToken);
            // A new user carries the realm's default required actions, which refuse the password grant it signs in with.
            await keycloak.RequireActionsAsync(user, [], cancellationToken);
            client = await aspire.CreateHostClientAsync(name);
            var pharmacy = await CertificationIssuing.ManagedPharmacyAsync(aspire, client, cancellationToken);
            return new OwnManager(keycloak, user, client, pharmacy);
        }
        catch (Exception setUp)
        {
            client?.Dispose();
            try
            {
                await keycloak.DeleteUserAsync(user, CancellationToken.None);
            }
            catch (Exception cleanUp)
            {
                // The set-up's failure stays the first cause the test reports; the failed clean-up comes second.
                throw new AggregateException(setUp, cleanUp);
            }

            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await keycloak.DeleteUserAsync(user, CancellationToken.None);
    }
}
