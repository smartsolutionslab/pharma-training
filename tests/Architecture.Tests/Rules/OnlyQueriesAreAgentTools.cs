using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// An agent's tool reads unless the user confirms it: every request a module makes a tool of with
/// <c>DispatcherTool.For&lt;TRequest&gt;</c> is a query (<see cref="IQuery{TResult}"/>), and every one it makes a tool of
/// with <c>DispatcherTool.ForConfirmedCommand&lt;TCommand&gt;</c> is a command (<see cref="ICommand{TResult}"/>). A command
/// changes state for the user on the model's word, so it runs only once the user confirmed the call in the agent panel
/// (docs/adr/0059); a query needs no confirmation. The requests are found in the compiled code as
/// EveryAgentToolRequestIsValid finds them.
/// </summary>
public sealed class OnlyQueriesAreAgentTools : IArchitectureRule
{
    public string Description => "Every request a module makes an agent's tool of with DispatcherTool.For is a query; a command is a tool only through DispatcherTool.ForConfirmedCommand, which the agent panel confirms first (docs/adr/0059), and a query never through it.";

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
            public static AITool Tool(IDispatcher dispatcher) => DispatcherTool.For<PlantedCommand>(dispatcher, "planted");
        }
        """).With(
        "src/Modules/Planted/Planted.Application/PlantedCommand.cs",
        """
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record PlantedCommand : ICommand<string>;
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. EveryAgentToolRequestIsValid.AllToolRequests(model)
            .Select(tool => tool.Confirmed ? ConfirmedViolation(tool.Request) : Violation(tool.Request))
            .OfType<string>()
            .Order(StringComparer.Ordinal)];
    }

    private static string? Violation(Type request)
    {
        if (Implements(request, typeof(IQuery<>))) return null;

        return Implements(request, typeof(ICommand<>))
            ? $"{request.FullName} is a command made an agent's tool with DispatcherTool.For: a command changes state on the model's word, so it is a tool only through DispatcherTool.ForConfirmedCommand, which asks for the user's confirmation in the agent panel first (docs/adr/0059)."
            : $"{request.FullName} is made an agent's tool but is not a query: an agent's tool is an IQuery<T> made with DispatcherTool.For, or an ICommand<T> made with DispatcherTool.ForConfirmedCommand behind the agent panel's confirmation (docs/adr/0059).";
    }

    private static string? ConfirmedViolation(Type request)
    {
        if (Implements(request, typeof(ICommand<>))) return null;

        return Implements(request, typeof(IQuery<>))
            ? $"{request.FullName} is a query made an agent's tool with DispatcherTool.ForConfirmedCommand: a query needs no confirmation, so make it a tool with DispatcherTool.For (docs/adr/0059)."
            : $"{request.FullName} is made an agent's tool with DispatcherTool.ForConfirmedCommand but is not a command: only an ICommand<T> is confirmed in the agent panel (docs/adr/0059).";
    }

    private static bool Implements(
        Type request,
        Type contract) =>
        request.GetInterfaces().Any(implemented => implemented.IsGenericType && implemented.GetGenericTypeDefinition() == contract);
}
