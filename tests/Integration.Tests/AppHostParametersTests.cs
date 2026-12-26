using Aspire.Hosting.Dotnet;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The AppHost's model parameters, read from its application model, which is built and never started. A parameter
/// without a value makes Aspire's run mode hold back every resource that references it until someone sets it, so the
/// model's endpoint and key default to empty: the application starts without a model and says so when one is needed.
/// </summary>
[Trait("Module", "All")]
public class AppHostParametersTests
{
    private const string Endpoint = "azure-openai-endpoint";

    private const string ApiKey = "azure-openai-api-key";

    private const string Deployment = "azure-openai-deployment";

    private const string ErasureClientSecret = "keycloak-erasure-client-secret";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task The_model_parameters_resolve_without_a_value_so_nothing_waits_for_them()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
        Unconfigured(builder);

        var endpoint = await Parameter(builder, Endpoint).GetValueAsync(timeout.Token);
        var key = Parameter(builder, ApiKey);
        var keyValue = await key.GetValueAsync(timeout.Token);
        var deployment = await Parameter(builder, Deployment).GetValueAsync(timeout.Token);

        // Optional (Aspire 17): unset, each resolves to no value, and a service is given no variable for it.
        endpoint.ShouldBeNull();
        keyValue.ShouldBeNull();
        key.Secret.ShouldBeTrue();
        deployment.ShouldBe("gpt-5-mini");
    }

    [Fact]
    public async Task A_configured_model_parameter_wins_over_its_default()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
        Unconfigured(builder);
        builder.Configuration[$"Parameters:{Endpoint}"] = "https://configured-resource.openai.azure.com";
        builder.Configuration[$"Parameters:{ApiKey}"] = "configured-key";

        var endpoint = await Parameter(builder, Endpoint).GetValueAsync(timeout.Token);
        var key = await Parameter(builder, ApiKey).GetValueAsync(timeout.Token);

        endpoint.ShouldBe("https://configured-resource.openai.azure.com");
        key.ShouldBe("configured-key");
    }

    [Fact]
    public async Task The_mail_parameters_have_their_defaults_and_reach_the_services_that_send_mail()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
        Unconfigured(builder);

        var mailFrom = builder.Resources.OfType<ParameterResource>().SingleOrDefault(parameter => parameter.Name == "mail-from");
        mailFrom.ShouldNotBeNull("the AppHost has no parameter mail-from");
        (await mailFrom.GetValueAsync(timeout.Token)).ShouldBe("noreply@example.com");
        // #514: the owner's address for operational alerts; in run mode Mailpit catches them. It is not the realm user
        // owner's address (owner@example.com), so an alert never lands among that user's mails.
        var ownerAddress = builder.Resources.OfType<ParameterResource>().SingleOrDefault(parameter => parameter.Name == "owner-address");
        ownerAddress.ShouldNotBeNull("the AppHost has no parameter owner-address");
        (await ownerAddress.GetValueAsync(timeout.Token)).ShouldBe("alerts@example.com");
        var mail = builder.Resources.OfType<IResourceWithConnectionString>().SingleOrDefault(resource => resource.Name == "mail");
        mail.ShouldNotBeNull("the AppHost has no connection string mail");
        mail.ConnectionStringExpression.ValueExpression.ShouldStartWith(
            "smtp://",
            Case.Sensitive,
            "in run mode the services send to Mailpit's SMTP endpoint, without credentials");
        mail.ConnectionStringExpression.ValueExpression.ShouldContain("{mailpit.bindings.smtp.", Case.Sensitive);

        var services = Services(builder);
        var senders = services.Where(SendsMail).ToList();
        senders.ShouldNotBeEmpty("no service host's project says <SendsMail>true</SendsMail>");
        services.Except(senders).ShouldNotBeEmpty("every service host's project says <SendsMail>true</SendsMail>");
        foreach (var service in senders)
        {
            var environment = await EnvironmentAsync(service, timeout.Token);

            environment.ShouldContainKey(
                "ConnectionStrings__mail",
                $"{service.Name} sends mail but does not read the connection string mail.");
            environment["ConnectionStrings__mail"].ShouldBe("{mail.connectionString}");
            environment.ShouldContainKey("Mail__From", $"{service.Name} sends mail but does not read Mail:From.");
            environment["Mail__From"].ShouldBe("{mail-from.value}");
            environment.ShouldContainKey(
                "Mail__OwnerAddress",
                $"{service.Name} sends mail but does not read Mail:OwnerAddress.");
            environment["Mail__OwnerAddress"].ShouldBe("{owner-address.value}");
            environment.ShouldContainKey(
                "Frontend__BaseUrl",
                $"{service.Name} sends mail but does not read Frontend:BaseUrl.");
            environment["Frontend__BaseUrl"].ShouldContain("{web.bindings.http.", Case.Sensitive);
        }
    }

    /// <summary>
    /// The mail settings go only to a service host whose project says it sends mail (docs/adr/0004); every other service
    /// has none of them, and the web app's address only where its project says <c>&lt;LinksToFrontend&gt;true&lt;/LinksToFrontend&gt;</c>
    /// (docs/adr/0030).
    /// </summary>
    [Fact]
    public async Task A_service_that_sends_no_mail_has_no_mail_connection_string_sender_or_frontend_url_in_run_mode()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
        Unconfigured(builder);

        var services = Services(builder);
        var silent = services.Where(service => !SendsMail(service)).ToList();
        silent.ShouldNotBeEmpty("every service host's project says <SendsMail>true</SendsMail>");
        foreach (var service in silent)
        {
            var environment = await EnvironmentAsync(service, timeout.Token);

            environment.ShouldNotContainKey(
                "ConnectionStrings__mail",
                $"{service.Name} sends no mail but reads the connection string mail.");
            environment.ShouldNotContainKey("Mail__From", $"{service.Name} sends no mail but reads Mail:From.");
            environment.ShouldNotContainKey(
                "Mail__OwnerAddress",
                $"{service.Name} sends no mail but reads Mail:OwnerAddress.");
            if (LinksToFrontend(service))
            {
                // A host that prints links into the web app without mailing gets its address alone (#50).
                environment.ShouldContainKey(
                    "Frontend__BaseUrl",
                    $"{service.Name} says <LinksToFrontend>true</LinksToFrontend> but does not read Frontend:BaseUrl.");
                environment["Frontend__BaseUrl"].ShouldContain("{web.bindings.http.", Case.Sensitive);
            }
            else
            {
                environment.ShouldNotContainKey(
                    "Frontend__BaseUrl",
                    $"{service.Name} sends no mail and links nowhere but reads Frontend:BaseUrl.");
            }
        }

        services.Where(SendsMail).ShouldNotBeEmpty("no service host's project says <SendsMail>true</SendsMail>");
    }

    [Fact]
    public async Task The_deployed_sender_has_no_published_default_as_frontend_url_has_none()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            ["--operation", "publish", "--environment", "staging"],
            timeout.Token);
        Unconfigured(builder);
        builder.ExecutionContext.IsPublishMode.ShouldBeTrue("the AppHost's model was not built in publish mode");

        // Published, the services' sender is the mail server's smtp-from, which Keycloak shares (docs/adr/0004).
        var frontendUrl = Parameter(builder, "frontend-url");
        var sender = Parameter(builder, "smtp-from");

        frontendUrl.Default.ShouldBeNull("frontend-url publishes a default");
        sender.Default.ShouldBeNull("smtp-from publishes a default, so a deployment that forgot it sends from that address");
    }

    /// <summary>
    /// #115 slice 6: one secret, generated once in run mode and kept in the AppHost's user secrets, is the erasure client's
    /// secret in both places that need it: Keycloak's realm import reads it as <c>KEYCLOAK_ERASURE_CLIENT_SECRET</c>, and the
    /// service that deletes accounts, Organisation, as <c>Keycloak:Accounts:ClientSecret</c>, beside Keycloak's internal
    /// address, the realm and the client's id. No other service reads any of them.
    /// </summary>
    [Fact]
    public async Task The_erasure_client_secret_is_a_generated_secret_given_to_keycloak_and_to_the_services_that_manage_accounts_alone()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
        Unconfigured(builder);

        var secret = builder.Resources.OfType<ParameterResource>().SingleOrDefault(parameter => parameter.Name == ErasureClientSecret);
        secret.ShouldNotBeNull($"the AppHost has no parameter {ErasureClientSecret}");
        secret.Secret.ShouldBeTrue($"{ErasureClientSecret} is not a secret parameter.");
        (await secret.GetValueAsync(timeout.Token)).ShouldNotBeNullOrWhiteSpace($"{ErasureClientSecret} has no generated value, so Keycloak's import and Organisation would wait for it.");

        var keycloak = builder.Resources.OfType<ContainerResource>().Single(resource => resource.Name == "keycloak");
        var keycloakEnvironment = await EnvironmentAsync(keycloak, timeout.Token);
        keycloakEnvironment.ShouldContainKey(
            "KEYCLOAK_ERASURE_CLIENT_SECRET",
            "Keycloak's realm import has no value for the erasure client's secret.");
        keycloakEnvironment["KEYCLOAK_ERASURE_CLIENT_SECRET"].ShouldBe($"{{{ErasureClientSecret}.value}}");

        var services = Services(builder);
        services.Select(service => service.Name).ShouldContain("organisation");
        foreach (var service in services)
        {
            var environment = await EnvironmentAsync(service, timeout.Token);
            if (service.Name == "organisation")
            {
                environment.ShouldContainKey(
                    "Keycloak__Accounts__ClientSecret",
                    "Organisation deletes accounts but does not read the erasure client's secret.");
                environment["Keycloak__Accounts__ClientSecret"].ShouldBe($"{{{ErasureClientSecret}.value}}");
                environment.ShouldContainKey(
                    "Keycloak__Accounts__Address",
                    "Organisation deletes accounts but does not read Keycloak's address.");
                environment["Keycloak__Accounts__Address"].ShouldContain("{keycloak.bindings.http.", Case.Sensitive);
                environment.ShouldContainKey("Keycloak__Accounts__Realm");
                environment["Keycloak__Accounts__Realm"].ShouldBe("pharma-training");
                environment.ShouldContainKey("Keycloak__Accounts__ClientId");
                environment["Keycloak__Accounts__ClientId"].ShouldBe("pharma-training-erasure");
            }
            else
            {
                environment.Keys.Where(key => key.StartsWith("Keycloak__Accounts__", StringComparison.Ordinal))
                    .ShouldBeEmpty($"{service.Name} manages no accounts but reads the erasure client's settings.");
            }
        }
    }

    private static bool SendsMail(DotnetProjectResource service) => ServiceHostMail.SendsMail(service.GetProjectMetadata().ProjectPath);

    private static bool LinksToFrontend(DotnetProjectResource service) => ServiceHostMail.LinksToFrontend(service.GetProjectMetadata().ProjectPath);

    /// <summary>The service's environment as the model sets it, values unresolved.</summary>
    private static async Task<Dictionary<string, string>> EnvironmentAsync(
        IResource service,
        CancellationToken cancellationToken)
    {
        var configuration = await ExecutionConfigurationBuilder.Create(service)
            .WithEnvironmentVariablesConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Publish),
                NullLogger.Instance,
                cancellationToken);
        return configuration.EnvironmentVariables.ToDictionary(
            variable => variable.Key,
            variable => variable.Value,
            StringComparer.Ordinal);
    }

    /// <summary>A developer's user secrets must not decide what these tests see.</summary>
    private static void Unconfigured(IDistributedApplicationTestingBuilder builder)
    {
        builder.Configuration[$"Parameters:{Endpoint}"] = null;
        builder.Configuration[$"Parameters:{ApiKey}"] = null;
    }

    private static ParameterResource Parameter(
        IDistributedApplicationTestingBuilder builder,
        string name) =>
        builder.Resources.OfType<ParameterResource>().Single(parameter => parameter.Name == name);

    /// <summary>Every module's service host, found as the AppHost finds them: src/Services/*/Host/Host.csproj.</summary>
    private static List<DotnetProjectResource> Services(IDistributedApplicationTestingBuilder builder) =>
        [.. builder.Resources.OfType<DotnetProjectResource>()
            .Where(project => IsServiceHost(project.GetProjectMetadata().ProjectPath))
            .OrderBy(project => project.Name, StringComparer.Ordinal)];

    private static bool IsServiceHost(string projectPath)
    {
        var host = Path.GetDirectoryName(projectPath);
        var service = Path.GetDirectoryName(host);
        var services = Path.GetDirectoryName(service);
        return Path.GetFileName(projectPath) == "Host.csproj"
            && Path.GetFileName(host) == "Host"
            && Path.GetFileName(services) == "Services";
    }
}
