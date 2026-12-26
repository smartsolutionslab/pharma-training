using Wolverine.AzureServiceBus;
using Wolverine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using JasperFx;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// What a service needs of messaging is checked before the host starts (docs/adr/0053): its subscription's name, which the
/// AppHost gives as <c>Messaging:Subscription</c>, and, given the namespace's address without a key, its own managed
/// identity. Without either the host stops at start, naming what is missing, rather than failing at the first message.
/// </summary>
public class MessagingStartupTests
{
    private static readonly string Emulator = ServiceBusEmulator.ConnectionString();

    [Fact]
    public void A_service_without_its_subscription_stops_the_host_at_start()
    {
        var configuration = Configuration(Emulator, subscription: null);

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldBe("Messaging:Subscription is missing; the AppHost names the service's subscription after its module.");
    }

    [Fact]
    public void A_service_given_the_namespace_without_a_key_or_an_identity_stops_the_host_at_start()
    {
        var configuration = Configuration("https://pharma.servicebus.windows.net:443/", subscription: "compliance");

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldContain("AZURE_CLIENT_ID names no managed identity");
    }

    [Fact]
    public void A_service_given_a_key_for_a_namespace_other_than_the_emulator_stops_the_host_at_start()
    {
        var configuration = Configuration(
            "Endpoint=sb://pharma.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=placeholder",
            subscription: "compliance");

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldContain("only the emulator's");
    }

    [Fact]
    public void A_key_for_a_real_namespace_marked_as_the_emulator_stops_the_host_at_start()
    {
        var configuration = Configuration(
            ServiceBusEmulator.ConnectionString("sb://pharma.servicebus.windows.net"),
            subscription: "compliance");

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldContain("only the emulator's");
    }

    [Theory]
    [InlineData("sb://localhost")]
    [InlineData("sb://localhost:5672")]
    [InlineData("sb://127.0.0.1:5672")]
    public void A_service_given_the_emulator_on_this_machine_starts(string endpoint)
    {
        var configuration = Configuration(ServiceBusEmulator.ConnectionString(endpoint), subscription: "compliance");

        Should.NotThrow(() => new ServiceCollection().AddMessaging(configuration, []));
    }

    [Fact]
    public void A_service_given_the_emulators_connection_string_and_its_subscription_starts()
    {
        var configuration = Configuration(Emulator, subscription: "compliance");

        Should.NotThrow(() => new ServiceCollection().AddMessaging(configuration, []));
    }

    /// <summary>
    /// #596: every Service Bus listener prefetches one receive batch. With prefetch 0, a message the broker sends onto the
    /// credit a partial batch left open arrives while no receive call waits; the SDK releases it, and the emulator held
    /// some of those for their whole lock (60 s) before delivering them again. With a prefetch, the link keeps them for the
    /// next receive.
    /// </summary>
    [Fact]
    public async Task A_service_prefetches_one_receive_batch_on_every_listener()
    {
        var configuration = Configuration(Emulator, subscription: "compliance");
        await using var provider = new ServiceCollection().AddLogging().AddMessaging(
            configuration,
            []).BuildServiceProvider();

        var options = provider.GetRequiredService<WolverineOptions>();

        options.Transports.GetOrCreate<AzureServiceBusTransport>().PrefetchCount.ShouldBe(20);
    }

    /// <summary>
    /// #676: outside development a service runs the handler code generated into its own assembly. Wolverine searches the
    /// assembly another of its libraries settled on first in the process unless the host names one; in an event-sourced
    /// service that is Marten's, set up in BuildingBlocks, where no handler code is, and the service did not start.
    /// </summary>
    [Fact]
    public async Task A_service_loads_its_handler_code_from_its_own_assembly_whatever_the_event_store_settled_on()
    {
        JasperFxOptions.RememberedApplicationAssembly = typeof(ModuleEventStore).Assembly;
        try
        {
            var configuration = Configuration(Emulator, subscription: "learning");
            await using var provider = new ServiceCollection().AddLogging().AddMessaging(
                configuration,
                []).BuildServiceProvider();

            provider.GetRequiredService<WolverineOptions>().ApplicationAssembly.ShouldBe(typeof(MessagingStartupTests).Assembly);
        }
        finally
        {
            JasperFxOptions.ResetRememberedApplicationAssembly();
        }
    }

    private static IConfiguration Configuration(
        string messaging,
        string? subscription)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:database"] = "Host=localhost;Database=compliance",
            ["ConnectionStrings:messaging"] = messaging,
        };
        if (subscription is not null)
        {
            settings["Messaging:Subscription"] = subscription;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
