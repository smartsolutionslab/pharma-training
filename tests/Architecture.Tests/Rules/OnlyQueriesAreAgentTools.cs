using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// An agent's tool only reads: every request a module makes a tool of with <c>DispatcherTool.For&lt;TRequest&gt;</c> is a
/// query (<see cref="IQuery{TResult}"/>). A command changes state for the user on the model's word, so it needs a
/// confirmation step in the agent panel before it can be a tool (docs/adr/0059). The requests are found in the compiled
/// code as EveryAgentToolRequestIsValid finds them.
/// </summary>
public sealed class OnlyQueriesAreAgentTools : IArchitectureRule
{
    public string Description => "Every request a module makes an agent's tool of is a query; a command needs a confirmation step in the agent panel first (docs/adr/0059).";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return [.. EveryAgentToolRequestIsValid.AllToolRequests(model)
            .Where(request => !Implements(request, typeof(IQuery<>)))
            .Select(request => Implements(request, typeof(ICommand<>))
                ? $"{request.FullName} is a command made an agent's tool: a command changes state on the model's word, so it needs a confirmation step in the agent panel first (docs/adr/0059). Make the tool a query, or add the confirmation step."
                : $"{request.FullName} is made an agent's tool but is not a query: an agent's tool is an IQuery<T> until a command has a confirmation step in the agent panel (docs/adr/0059).")
            .Order(StringComparer.Ordinal)];
    }

    private static bool Implements(
        Type request,
        Type contract) =>
        request.GetInterfaces().Any(implemented => implemented.IsGenericType && implemented.GetGenericTypeDefinition() == contract);
}
