using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
        var configuration = Configuration("Endpoint=sb://pharma.servicebus.windows.net/;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=placeholder", subscription: "compliance");

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldContain("only the emulator's");
    }

    [Fact]
    public void A_key_for_a_real_namespace_marked_as_the_emulator_stops_the_host_at_start()
    {
        var configuration = Configuration(ServiceBusEmulator.ConnectionString("sb://pharma.servicebus.windows.net"), subscription: "compliance");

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
    /// #590: how long a listener waits on Service Bus for a message before it asks again, <c>Messaging:ReceiveWait</c>, is
    /// optional; without it Wolverine's own five seconds stand. The integration tests set it to spare the emulator the polls
    /// of every subscription. A wait Service Bus would not honour stops the host at start.
    /// </summary>
    [Theory]
    [InlineData("00:00:00")]
    [InlineData("00:00:00.5")]
    [InlineData("00:01:01")]
    [InlineData("soon")]
    public void A_receive_wait_outside_one_to_sixty_seconds_stops_the_host_at_start(string wait)
    {
        var configuration = Configuration(Emulator, subscription: "compliance", receiveWait: wait);

        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddMessaging(configuration, []))
            .Message.ShouldStartWith($"Messaging:ReceiveWait is {wait}; ", Case.Sensitive);
    }

    [Theory]
    [InlineData("00:00:01")]
    [InlineData("00:00:30")]
    [InlineData("00:01:00")]
    public void A_service_given_a_receive_wait_of_one_to_sixty_seconds_starts(string wait)
    {
        var configuration = Configuration(Emulator, subscription: "compliance", receiveWait: wait);

        Should.NotThrow(() => new ServiceCollection().AddMessaging(configuration, []));
    }

    private static IConfiguration Configuration(string messaging, string? subscription, string? receiveWait = null)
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

        if (receiveWait is not null)
        {
            settings["Messaging:ReceiveWait"] = receiveWait;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
