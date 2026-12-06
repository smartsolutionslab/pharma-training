using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>An agent's tools as a module makes them, for the rules that read tool requests from compiled code.</summary>
public static class ProbeAgentTools
{
    public static IReadOnlyList<AIFunction> All(IDispatcher dispatcher) =>
    [
        DispatcherTool.For<ProbeToolCommand>(dispatcher, "Changes something."),
        DispatcherTool.For<ProbeToolQueryTakingTheActorFromTheModel>(dispatcher, "Asks for someone the model names."),
        DispatcherTool.For<ProbeToolQueryTakingTheActorFromTheCaller>(dispatcher, "Asks for the caller."),
        DispatcherTool.For<ProbeToolQueryNamingALearner>(dispatcher, "Asks for a learner the model names."),
        DispatcherTool.For<ProbeToolQueryChoosingWithoutAReason>(
            dispatcher,
            "Asks for a learner chosen without a reason."),
        DispatcherTool.For<ProbeToolQueryChoosingForAnotherHandler>(
            dispatcher,
            "Asks for a learner chosen for another handler."),
        DispatcherTool.For<ProbeToolQueryNamingPeopleByGuid>(dispatcher, "Asks for people the model names by a Guid."),
        DispatcherTool.For<ProbeToolQueryNamingPeopleByValueObject>(
            dispatcher,
            "Asks for people the model names by a value object or a list."),
        DispatcherTool.For<ProbeToolQueryNamingNoOne>(dispatcher, "Asks for things that only look like people."),
    ];
}
