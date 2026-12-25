using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// The hosts the rules read: each with every endpoint mapped but nothing started, so no hosted service runs and the
/// configuration Aspire would provide only has to be present, never reachable. A host is built once per entry point
/// and environment for the whole run, however many rules read it; the settings come from the packs that own them.
/// </summary>
public static class MappedHosts
{
    private static readonly ConcurrentDictionary<(Type EntryPoint, string Environment), Lazy<IServiceProvider>> Built =
        new();

    /// <summary>
    /// The services of the host whose entry point is <paramref name="entryPoint"/> (its <c>Program</c>), in
    /// <paramref name="environment"/>, built on the first call and shared by every later one.
    /// </summary>
    public static IServiceProvider Of(
        Type entryPoint,
        string environment) =>
        Built.GetOrAdd(
            (entryPoint, environment),
            key => new Lazy<IServiceProvider>(() => Build(key.EntryPoint, key.Environment))).Value;

    /// <summary>
    /// The environment and the settings every host a rule builds needs: connection strings and authorities that are
    /// present, never reached. A rule that builds a host of its own (one that serves requests) configures it here too.
    /// </summary>
    public static void Configure(
        IWebHostBuilder builder,
        string environment)
    {
        Ensure.That(builder).IsNotNull();

        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:database", "Host=localhost;Database=unused");
        builder.UseSetting("ConnectionStrings:messaging", ServiceBusEmulator.ConnectionString());
        builder.UseSetting("Messaging:Subscription", "unused");
        builder.UseSetting("Authentication:Authority", "https://localhost/realms/unused");
        builder.UseSetting("ConnectionStrings:mail", "smtp://localhost");
        builder.UseSetting("Mail:From", "noreply@example.com");
        builder.UseSetting("Frontend:BaseUrl", "https://app.example");
    }

    private static IServiceProvider Build(
        Type entryPoint,
        string environment)
    {
        var host = (IMappedHost)Activator.CreateInstance(
            typeof(MappedHost<>).MakeGenericType(entryPoint),
            environment)!;
        return host.Services;
    }

    private interface IMappedHost
    {
        IServiceProvider Services { get; }
    }

    /// <summary>The host, configured by <see cref="Configure"/>, with every hosted service taken out.</summary>
    private sealed class MappedHost<TEntryPoint>(string environment) : WebApplicationFactory<TEntryPoint>, IMappedHost
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            Configure(builder, environment);
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }
}
