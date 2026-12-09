using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.TalkToTheAssistant;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests;

/// <summary>
/// The bound of an agent's run (<see cref="AssistantRun"/>, #662, #684). The run itself reads the empty Guid as no
/// pharmacy, so no caller that starts one has to remember to. A run that is never started allows every pharmacy, so
/// every handler that builds an agent takes the request's run, to start it before the agent runs.
/// </summary>
public sealed class AssistantRunTests
{
    [Fact]
    public void A_run_started_with_the_empty_guid_selects_no_pharmacy()
    {
        var run = new AssistantRun();

        run.StartAgentRun(Option<Guid>.Some(Guid.Empty));

        run.Allows(Guid.Empty).ShouldBeFalse("the empty Guid names no pharmacy, so a run started with it selects none");
        run.Allows(Guid.CreateVersion7()).ShouldBeFalse("a run that selected no pharmacy allows none");
    }

    [Fact]
    public void Every_handler_that_runs_an_agent_starts_its_run()
    {
        var handlersWithAModel = typeof(AssistantRun).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && IsHandler(type))
            .Where(type => Constructors(type).Any(TakesTheModel))
            .ToList();

        handlersWithAModel.ShouldContain(
            typeof(TalkToTheAssistantHandler),
            "the guard finds the panel's handler, so it cannot pass with no handler found");
        handlersWithAModel.ShouldContain(
            typeof(AskTheAssistantHandler),
            "the guard finds a question's handler, so it cannot pass with no handler found");
        handlersWithAModel
            .Where(type => Constructors(type).Any(constructor =>
                TakesTheModel(constructor) && !TakesTheRun(constructor)))
            .Select(type => type.FullName)
            .ShouldBeEmpty(
                "a handler that takes the model runs an agent, so it takes the request's AssistantRun and calls "
                + "StartAgentRun before the agent runs: a run never started allows every pharmacy, so its tools would "
                + "read and assign in any");
    }

    private static bool IsHandler(Type type) => type.GetInterfaces().Any(contract =>
        contract.IsGenericType
        && (contract.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)
            || contract.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)));

    private static ConstructorInfo[] Constructors(Type type) =>
        type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static bool TakesTheModel(ConstructorInfo constructor) =>
        constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(IChatClient));

    private static bool TakesTheRun(ConstructorInfo constructor) =>
        constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(AssistantRun));
}
