using System.Collections.Concurrent;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The published <c>auth</c> proxy (<c>src/AppHost/Wiring/AuthProxy.cs</c>) as a test runs it: YARP on real Kestrel, which
/// normalises the path as the published container does, with the routes an environment's model configures, its cluster
/// pointed at run mode's Keycloak, for the tests that send a client's requests through it (<see cref="AuthProxyPathTests"/>).
/// </summary>
internal static class PublishedAuthProxy
{
    private const string Auth = "auth";

    private const string ReverseProxy = "REVERSEPROXY__";

    /// <summary>
    /// The auth proxy as the environment publishes it, its cluster pointed at run mode's Keycloak; dispose it. Each request
    /// it forwards goes into <paramref name="forwarded"/>.
    /// </summary>
    public static async Task<WebApplication> StartAsync(
        AspireFixture aspire,
        string environment,
        CancellationToken cancellationToken,
        ConcurrentQueue<string>? forwarded = null)
    {
        var keycloakAddress = $"{aspire.App.GetEndpoint("keycloak", "http")}".TrimEnd('/');
        Dictionary<string, string?> settings;
        await using (var model = await PublishedAppHost.ModelAsync(environment, cancellationToken))
        {
            var auth = model.Resources.SingleOrDefault(resource => resource.Name == Auth);
            auth.ShouldNotBeNull("Published, there is no auth proxy.");
            var context = new EnvironmentCallbackContext(
                model.ExecutionContext,
                auth,
                cancellationToken: cancellationToken);
            foreach (var callback in auth.Annotations.OfType<EnvironmentCallbackAnnotation>())
            {
                await callback.Callback(context);
            }

            settings = context.EnvironmentVariables
                .Where(variable => variable.Key.StartsWith(ReverseProxy, StringComparison.Ordinal))
                .ToDictionary(
                    variable => variable.Key.Replace("__", ":", StringComparison.Ordinal),
                    variable => (string?)Setting(variable.Key, variable.Value, keycloakAddress),
                    StringComparer.OrdinalIgnoreCase);
        }

        settings.ShouldNotBeEmpty("The published auth proxy configures no routes.");

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
        var proxy = builder.Build();

        // Every request one of the proxy's routes matched, so it goes on to Keycloak: the only endpoints here are YARP's.
        proxy.Use((context, next) =>
        {
            if (context.GetEndpoint() is not null)
            {
                forwarded?.Enqueue($"{context.Request.Path}");
            }

            return next(context);
        });
        proxy.MapReverseProxy();
        await proxy.StartAsync(cancellationToken);
        return proxy;
    }

    /// <summary>The proxy's address and the path exactly as written: no dot segment removed, no escape decoded.</summary>
    public static Uri Raw(
        WebApplication proxy,
        string path) =>
        new(
            $"{proxy.Urls.First().TrimEnd('/')}{path}",
            new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

    /// <summary>A client that stops at every redirect; the caller disposes it.</summary>
    public static HttpClient Client() => new(
        new SocketsHttpHandler { AllowAutoRedirect = false },
        disposeHandler: true);

    /// <summary>A setting of the published proxy as it reads it; a destination's address becomes run mode's Keycloak.</summary>
    private static string Setting(
        string name,
        object value,
        string keycloakAddress)
    {
        if (name.EndsWith("__ADDRESS", StringComparison.Ordinal)) return keycloakAddress;

        return value.ShouldBeOfType<string>($"The auth proxy's setting {name} is not a literal; this test cannot mirror it.");
    }
}
