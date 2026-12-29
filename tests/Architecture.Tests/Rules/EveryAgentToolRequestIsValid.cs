using System.Reflection;
using System.Reflection.Emit;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// Every request a module makes a tool of, with <see cref="DispatcherTool"/><c>.For&lt;TRequest&gt;</c> or
/// <c>.ForConfirmedCommand&lt;TCommand&gt;</c>, is one the tool can take: the build fails on what
/// <see cref="DispatcherTool.Problems"/> or <see cref="DispatcherTool.ConfirmedCommandProblems"/> refuses, which is what
/// would fail when the agent is created. The requests are found in the compiled code, lambdas and async methods
/// included; a request made a tool by reflection is not.
/// </summary>
public sealed class EveryAgentToolRequestIsValid : IArchitectureRule
{
    internal const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    public string Description => "Every command or query a module makes an agent's tool of is one DispatcherTool accepts: a command or query (a command only through ForConfirmedCommand, a query only through For).";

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
            public static AITool Tool(IDispatcher dispatcher) => DispatcherTool.For<PlantedText>(dispatcher, "planted");
        }
        """).With(
        "src/Modules/Planted/Planted.Application/PlantedText.cs",
        """
        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record PlantedText;
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        return AllToolRequests(model)
            .SelectMany(tool => tool.Confirmed
                ? DispatcherTool.ConfirmedCommandProblems(tool.Request)
                : DispatcherTool.Problems(tool.Request))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
    }

    /// <summary>
    /// The request of every <c>DispatcherTool.For&lt;TRequest&gt;</c> and <c>DispatcherTool.ForConfirmedCommand&lt;TCommand&gt;</c>
    /// the modules call, each once for each of the two that makes it a tool.
    /// </summary>
    internal static IReadOnlyList<ToolRequest> AllToolRequests(ArchitectureModel model) =>
        [.. model.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
            .SelectMany(ToolRequests)
            .Distinct()
            .OrderBy(tool => tool.Request.FullName, StringComparer.Ordinal)
            .ThenBy(tool => tool.Confirmed)];

    /// <summary>
    /// The request of every <c>DispatcherTool.For&lt;TRequest&gt;</c> and <c>DispatcherTool.ForConfirmedCommand&lt;TCommand&gt;</c>
    /// a method body calls, with which of the two made it a tool.
    /// </summary>
    internal static IEnumerable<ToolRequest> ToolRequests(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        var typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;

        var position = 0;
        while (position < il.Length)
        {
            var twoBytes = il[position] == 0xFE;
            var code = OpCodesByValue[twoBytes ? unchecked((short)(0xFE00 | il[position + 1])) : il[position]];
            position += twoBytes ? 2 : 1;

            if ((code == OpCodes.Call || code == OpCodes.Callvirt)
                && method.Module.ResolveMember(
                    BitConverter.ToInt32(il, position),
                    typeArguments,
                    methodArguments) is MethodInfo { IsGenericMethod: true } called
                && called.DeclaringType == typeof(DispatcherTool)
                && called.Name is nameof(DispatcherTool.For) or nameof(DispatcherTool.ForConfirmedCommand))
            {
                yield return new ToolRequest(
                    called.GetGenericArguments()[0],
                    called.Name == nameof(DispatcherTool.ForConfirmedCommand));
            }

            position += OperandSize(code, il, position);
        }
    }

    private static int OperandSize(
        OpCode code,
        byte[] il,
        int position) => code.OperandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
            _ => 4,
        };

    /// <summary>A request a module makes an agent's tool of, and whether <c>DispatcherTool.ForConfirmedCommand</c> made it one.</summary>
    internal sealed record ToolRequest(
        Type Request,
        bool Confirmed);
}
