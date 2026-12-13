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
        DispatcherTool.For<ProbeToolQueryHoldingTheLearnersGuid>(dispatcher, "Asks for a learner held as a Guid."),
        DispatcherTool.For<ProbeToolQueryListingLearners>(dispatcher, "Asks for learners the model names."),
        DispatcherTool.For<ProbeToolQueryWithAnOptionalCaller>(dispatcher, "Asks for an optional caller."),
        DispatcherTool.For<ProbeToolQueryNestingAPerson>(dispatcher, "Asks with a person inside a filter."),
        DispatcherTool.For<ProbeToolQueryMarkingEveryPerson>(dispatcher, "Asks for the caller and chosen colleagues."),
        DispatcherTool.For<ProbeToolQueryChoosingWhoActs>(dispatcher, "Asks for whoever the model says acts."),
        DispatcherTool.For<ProbeToolQueryNamingPeopleByIdentifier>(
            dispatcher,
            "Asks for people the model names by identifiers."),
        DispatcherTool.For<ProbeToolQueryMarkingEveryIdentifier>(
            dispatcher,
            "Asks for the caller and chosen colleagues by identifiers."),
        DispatcherTool.For<ProbeToolQueryHoldingItself>(dispatcher, "Asks with another of itself inside."),
        DispatcherTool.ForConfirmedCommand<ProbeConfirmedToolCommand>(
            dispatcher,
            "Changes something once the user confirmed it."),
        DispatcherTool.ForConfirmedCommand<ProbeConfirmedToolQuery>(
            dispatcher,
            "Asks for something behind a confirmation it does not need."),
    ];
}
