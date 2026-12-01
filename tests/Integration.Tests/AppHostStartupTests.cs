using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Testing;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// How fast and how reproducibly the application starts in run mode, read from the AppHost's model, which is built and
/// never started. The containers outlive the AppHost, so a restart finds them running and healthy; a service starts
/// without waiting for Keycloak, whose metadata it reads on its first request; and the broker runs one version on every
/// machine, by digest.
/// </summary>
public class AppHostStartupTests
{
    private const string Keycloak = "keycloak";

    // RabbitMQ 4.3.8's multi-platform index digests: with the management plugin in run mode, without it published.
    // The Service Bus emulator 2.0.1 and SQL Server 2022 CU28's index digests (docs/adr/0053, src/AppHost/Wiring/Messaging.cs).
    private const string EmulatorDigest = "5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3";

    private const string SqlServerDigest = "4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f";

    private static readonly TimeSpan ModelTimeout = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task Run_mode_keeps_every_container_running_between_runs()
    {
        await using var builder = await RunModeAsync();

        var containers = builder.Resources.Where(resource => resource.Annotations.OfType<ContainerImageAnnotation>().Any()).ToList();

        containers.ShouldNotBeEmpty();
        containers
            .Where(container => container.Annotations.OfType<ContainerLifetimeAnnotation>().LastOrDefault()?.Lifetime != ContainerLifetime.Persistent)
            .Select(container => container.Name)
            .ShouldBeEmpty("These containers are created again at every start; run mode keeps them with ContainerLifetime.Persistent.");
    }

    [Fact]
    public async Task No_service_waits_for_Keycloak_but_the_edge_does()
    {
        await using var builder = await RunModeAsync();

        // The service hosts, found as the AppHost finds them (src/Services/<Module>/Host/Host.csproj).
        var services = builder.Resources.OfType<DotnetProjectResource>()
            .Where(project => IsServiceHost(project.GetProjectMetadata().ProjectPath))
            .ToList();

        services.ShouldNotBeEmpty();
        services
            .Where(service => service.Annotations.OfType<WaitAnnotation>().Any(wait => wait.Resource.Name == Keycloak))
            .Select(service => service.Name)
            .ShouldBeEmpty("A service reads Keycloak's metadata on its first request; waiting for Keycloak delays its start by Keycloak's.");
        var edge = builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == "host");
        edge.Annotations.OfType<WaitAnnotation>().ShouldContain(
            wait => wait.Resource.Name == Keycloak,
            "The edge is healthy only once a user can sign in, which the integration tests and the web app wait for.");
    }

    // A tag pushed again cannot change what every machine runs: the emulator and its SQL Server by digest, as the broker
    // was (#445). Aspire's own SQL Server tag, 2022-latest, moves with every update.
    [Fact]
    public async Task Run_mode_runs_the_service_bus_emulator_and_its_sql_server_by_digest()
    {
        await using var builder = await RunModeAsync();

        var images = builder.Resources
            .Select(resource => (resource.Name, Image: resource.Annotations.OfType<ContainerImageAnnotation>().SingleOrDefault()))
            .Where(resource => resource.Image is not null)
            .ToDictionary(resource => resource.Name, resource => resource.Image!, StringComparer.Ordinal);

        images.ShouldContainKey("messaging", "The emulator is no container in run mode.");
        images["messaging"].Image.ShouldBe("azure-messaging/servicebus-emulator");
        images["messaging"].SHA256.ShouldBe(EmulatorDigest);
        var sqlServer = images.Where(image => image.Value.Image == "mssql/server").ShouldHaveSingleItem("The emulator's SQL Server is no container in run mode.");
        sqlServer.Value.SHA256.ShouldBe(SqlServerDigest);
    }

    private static bool IsServiceHost(string projectPath)
    {
        var host = Path.GetDirectoryName(projectPath);
        var services = Path.GetDirectoryName(Path.GetDirectoryName(host));
        return Path.GetFileName(projectPath) == "Host.csproj"
            && Path.GetFileName(host) == "Host"
            && Path.GetFileName(services) == "Services";
    }

    private static async Task<IDistributedApplicationTestingBuilder> RunModeAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ModelTimeout);
        return await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
    }
}
