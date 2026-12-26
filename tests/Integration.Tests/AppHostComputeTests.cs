using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure.AppContainers;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What runs in the Container Apps environment: the edge, every service, Keycloak, the auth proxy in front of it and the
/// broker, each a Container App with one replica always running; only the edge and the auth proxy are reachable from
/// outside. Staging has the Aspire dashboard, behind Azure's sign-in; production has none.
/// </summary>
[Trait("Scope", "Platform")]
public class AppHostComputeTests
{
    // Staging's Mailpit answers outside too: its inbox, behind basic auth, is what the staging end-to-end run reads (#130).
    [Theory]
    [InlineData(PublishedAppHost.Production, new[] { "auth", "host" })]
    [InlineData(PublishedAppHost.Staging, new[] { "auth", "host", "mailpit" })]
    public async Task Only_the_edge_and_the_auth_proxy_are_external_and_on_staging_mailpits_inbox(
        string environment,
        string[] expected)
    {
        await using var builder = await PublishedAppHost.ModelAsync(environment, TestContext.Current.CancellationToken);

        var external = builder.Resources
            .Where(resource => resource.Annotations.OfType<EndpointAnnotation>().Any(endpoint => endpoint.IsExternal))
            .Select(resource => resource.Name)
            .Order(StringComparer.Ordinal);

        external.ShouldBe(
            expected,
            ignoreOrder: false,
            $"Published to {environment}, only these should be reachable from outside.");
    }

    [Fact]
    public async Task The_edge_every_service_keycloak_and_the_auth_proxy_are_container_apps_and_messaging_is_none()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);
        var expected = PublishedAppHost.Services(builder).Select(service => service.Name).Concat(["auth", "host", "keycloak"]);

        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);

        expected.Except(bicep.ContainerApps.Keys).ShouldBeEmpty("These are not published as Container Apps.");
        bicep.ContainerApps.ShouldNotContainKey(
            "messaging",
            "Messaging is a Service Bus namespace once published, not a broker of our own (docs/adr/0053).");
    }

    [Fact]
    public async Task Every_container_app_keeps_one_replica()
    {
        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);

        bicep.ContainerApps.ShouldNotBeEmpty();
        foreach (var (name, module) in bicep.ContainerApps)
        {
            PublishedBicep.Block(module, "scale").ShouldMatch(@"minReplicas:\s*1\b", $"{name} may scale to zero.");
        }
    }

    [Fact]
    public async Task Keycloak_never_runs_a_second_replica()
    {
        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);

        bicep.ContainerApps.ShouldContainKey("keycloak");
        PublishedBicep.Block(bicep.ContainerApps["keycloak"], "scale").ShouldMatch(@"maxReplicas:\s*1\b");
    }

    [Fact]
    public async Task Staging_deploys_the_aspire_dashboard()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);
        builder.Resources.OfType<AzureContainerAppEnvironmentResource>().ShouldHaveSingleItem();

        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);

        bicep.Module("aca").ShouldContain(
            "aspire-dashboard",
            Case.Sensitive,
            "Staging's environment should have the Aspire dashboard, so its logs, traces and metrics can be read behind Azure's sign-in.");
    }

    [Fact]
    public async Task Production_deploys_no_dashboard()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Production,
            TestContext.Current.CancellationToken);
        builder.Resources.OfType<AzureContainerAppEnvironmentResource>().ShouldHaveSingleItem();

        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Production,
            TestContext.Current.CancellationToken);

        bicep.Module("aca").ShouldNotContain(
            "aspire-dashboard",
            Case.Sensitive,
            "Production's logs and traces hold real people's data; they stay in Log Analytics.");
    }
}
