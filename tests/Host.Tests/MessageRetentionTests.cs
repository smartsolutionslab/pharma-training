using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// ADR 0036 relies on Wolverine deleting a handled incoming envelope after <c>KeepAfterMessageHandling</c>, five minutes:
/// an erasure message's envelope, which holds the person's id, leaves the service's message storage then (#512), and the
/// erased-person sweep reads only those few minutes of handled membership messages. A setting changed for another reason,
/// or a Wolverine default that moves, would keep the id longer unnoticed; this fails instead. When it does, reread ADR 0036
/// ("What is left" and "Organisation's own confirmation messages") before moving the expectation.
/// </summary>
public class MessageRetentionTests
{
    private static readonly TimeSpan Expected = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task A_handled_envelope_is_kept_five_minutes_as_adr_0036_relies_on()
    {
        // Resolving the options applies the host's configuration without starting Wolverine or reaching the database.
        await using var provider = new ServiceCollection().AddLogging().AddMessaging(
            Configuration(),
            []).BuildServiceProvider();

        var options = provider.GetRequiredService<WolverineOptions>();

        options.Durability.KeepAfterMessageHandling.ShouldBe(
            Expected,
            "ADR 0036 relies on handled envelopes leaving after five minutes: reread it before moving this.");
    }

    /// <summary>A service's messaging settings, the emulator's connection string among them.</summary>
    private static IConfiguration Configuration()
    {
        var initialData = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:database"] = "Host=localhost;Database=organisation",
            ["ConnectionStrings:messaging"] = ServiceBusEmulator.ConnectionString(),
            ["Messaging:Subscription"] = "organisation",
        };

        return new ConfigurationBuilder()
            .AddInMemoryCollection(initialData)
            .Build();
    }
}
