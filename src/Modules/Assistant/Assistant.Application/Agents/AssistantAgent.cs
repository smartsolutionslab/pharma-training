using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CountWords;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;

/// <summary>
/// The sample agent of the agent panel: instructions for the model, and this module's own use cases as its tools, each
/// sent through the dispatcher. Give it the use cases a user should reach by talking to it.
/// </summary>
public static class AssistantAgent
{
    public static AIAgent Create(
        IChatClient model,
        IDispatcher dispatcher) =>
        model.AsAIAgent(
            instructions: "You help with the words of a text. Use the tools for every count; never guess one.",
            name: "assistant",
            description: "Answers questions about the words of a text.",
            tools:
            [
                DispatcherTool.For<CountWords>(dispatcher, "Counts the words of a text."),
                DispatcherTool.For<SearchCourseContent>(
                    dispatcher,
                    "Finds the passages of the published course content that answer a question about the training."),
                DispatcherTool.For<ListMyOpenCourses>(
                    dispatcher,
                    "Lists the caller's own open courses in a pharmacy, overdue first, a page at a time."),
                DispatcherTool.For<ListTeamOverdueCourses>(
                    dispatcher,
                    "Lists the overdue courses of a pharmacy's team members, a page of members at a time."),
            ]);
}
