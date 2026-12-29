using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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

    public RuleScope Scope(ArchitectureModel model) => RuleScope.OfModules(model);

    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Application/PlantedAgent.cs",
        """
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
        using Microsoft.Extensions.AI;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public static class PlantedAgent
        {
            public static AITool Tool(IDispatcher dispatcher) => DispatcherTool.For<PlantedQuery>(dispatcher, "planted");
        }
        """).With(
        "src/Modules/Planted/Planted.Application/PlantedQuery.cs",
        """
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record PlantedQuery : IQuery<string>;
        """);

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

        var sent = model.ServiceHosts
            .SelectMany(entryPoint => Sent(
                model,
                entryPoint,
                Environments.Development).Concat(Sent(model, entryPoint, Environments.Production)))
            .ToHashSet();
        return [.. requests
            .Where(request => !sent.Contains((ServiceHost(request), request)))
            .Select(request => $"{request.FullName} is an agent's tool, but no endpoint of {ServiceHost(request)}, the service host of its module, sends it: mark the endpoint that sends it with .Sends<{request.Name}>(), whose authorization the tool then requires of its caller.")
            .Order(StringComparer.Ordinal)];
    }

    private static List<(string ServiceHost, Type Request)> Sent(
        ArchitectureModel model,
        Type entryPoint,
        string environment)
    {
        var services = model.HostsOf([entryPoint], environment).Single();
        var service = "src/Services/" + entryPoint.Assembly.GetName().Name!.Split('.')[^2] + "/Host";
        return [.. services.GetRequiredService<EndpointDataSource>().Endpoints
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
}
