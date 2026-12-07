using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// An agent's tool requires of its caller what the endpoints that send its request require, so every request a module
/// makes a tool of with <see cref="DispatcherTool"/><c>.For&lt;TRequest&gt;</c> or
/// <c>.ForConfirmedCommand&lt;TCommand&gt;</c> needs an endpoint marked <c>.Sends&lt;TRequest&gt;()</c> in the service
/// host of the request's own module, src/Services/&lt;Module&gt;/Host, which runs that module's agents: without one the
/// tool is refused at every call. It starts every service host and reads its own endpoint table once in Development and
/// once in Production, and counts an endpoint mapped in either.
/// </summary>
public sealed class EveryAgentToolRequestHasAnEndpoint : IArchitectureRule
{
    private const string ModulePrefix = "SmartSolutionsLab.PharmaTraining.Modules.";

    public string Description => "Every command or query a module makes an agent's tool of is sent by an endpoint marked .Sends<TRequest>(), whose authorization the tool then requires.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var requests = model.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(EveryAgentToolRequestIsValid.Declared).Cast<MethodBase>().Concat(type.GetConstructors(EveryAgentToolRequestIsValid.Declared)))
            .SelectMany(EveryAgentToolRequestIsValid.ToolRequests)
            .Select(tool => tool.Request)
            .ToHashSet();
        if (requests.Count == 0) return [];

        var sent = ServiceHostEntryPoints.All
            .SelectMany(entryPoint => Sent(
                entryPoint,
                Environments.Development).Concat(Sent(
                entryPoint,
                Environments.Production)))
            .ToHashSet();
        return [.. requests
            .Where(request => !sent.Contains((ServiceHost(request), request)))
            .Select(request => $"{request.FullName} is an agent's tool, but no endpoint of {ServiceHost(request)}, the service host of its module, sends it: mark the endpoint that sends it with .Sends<{request.Name}>(), whose authorization the tool then requires of its caller.")
            .Order(StringComparer.Ordinal)];
    }

    private static List<(string ServiceHost, Type Request)> Sent(
        Type entryPoint,
        string environment)
    {
        using var host = (IMappedHost)Activator.CreateInstance(
            typeof(MappedHost<>).MakeGenericType(entryPoint),
            environment)!;
        var service = "src/Services/" + entryPoint.Assembly.GetName().Name!.Split('.')[^2] + "/Host";
        return [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .SelectMany(endpoint => endpoint.Metadata.GetOrderedMetadata<SendsRequest>())
            .Select(sends => (service, sends.Request))];
    }

    /// <summary>src/Services/Billing/Host for a request declared in <c>SmartSolutionsLab.PharmaTraining.Modules.Billing.Application</c>.</summary>
    private static string ServiceHost(Type request)
    {
        var assembly = request.Assembly.GetName().Name!;
        var module = assembly.StartsWith(
            ModulePrefix,
            StringComparison.Ordinal) ? assembly[ModulePrefix.Length..].Split('.')[0] : assembly;
        return $"src/Services/{module}/Host";
    }

    private interface IMappedHost : IDisposable
    {
        IServiceProvider Services { get; }
    }

    /// <summary>
    /// The host with every endpoint mapped but nothing started: no hosted service runs, so the configuration Aspire
    /// would provide only has to be present, never reachable.
    /// </summary>
    private sealed class MappedHost<TEntryPoint>(string environment) : WebApplicationFactory<TEntryPoint>, IMappedHost
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:database", "Host=localhost;Database=unused");
            builder.UseSetting("ConnectionStrings:messaging", ServiceBusEmulator.ConnectionString());
            builder.UseSetting("Messaging:Subscription", "unused");
            builder.UseSetting("Authentication:Authority", "http://localhost/realms/unused");
            builder.UseSetting("ConnectionStrings:mail", "smtp://localhost");
            builder.UseSetting("Mail:From", "noreply@example.com");
            builder.UseSetting("Frontend:BaseUrl", "https://app.example");
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }
}
