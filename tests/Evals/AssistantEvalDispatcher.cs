using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The dispatcher the assistant's three tools are sent through in the evals: each request goes to the module's own
/// handler, which reaches Editorial and Compliance through <see cref="AssistantEvalModules"/>, the example's fakes of
/// their records. Every tool the agent called is kept by name, in the order it called them. A command, or a query the
/// evals do not know, fails the run.
/// </summary>
public sealed class AssistantEvalDispatcher(IReadOnlyList<AssistantCoursePassageDto> passages) : IDispatcher
{
    private readonly AssistantEvalModules modules = new(passages);

    private readonly List<string> toolsCalled = [];

    /// <summary>The tools the agent called, by their names as the model sees them, in the order it called them.</summary>
    public IReadOnlyList<string> ToolsCalled => toolsCalled;

    public Task<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"The assistant's evals send no command, but the agent sent {command?.GetType().Name}.");

    public async Task<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken)
    {
        switch (query)
        {
            case SearchCourseContent search:
                toolsCalled.Add(AssistantExamples.SearchCourseContentTool);
                return (TResult)(object)await new SearchCourseContentHandler(modules).HandleAsync(
                    search,
                    cancellationToken);
            case ListMyOpenCourses mine:
                toolsCalled.Add(AssistantExamples.ListMyOpenCoursesTool);
                return (TResult)(object)await new ListMyOpenCoursesHandler(modules).HandleAsync(
                    mine,
                    cancellationToken);
            case ListTeamOverdueCourses team:
                toolsCalled.Add(AssistantExamples.ListTeamOverdueCoursesTool);
                return (TResult)(object)await new ListTeamOverdueCoursesHandler(modules).HandleAsync(
                    team,
                    cancellationToken);
            default:
                throw new InvalidOperationException($"The assistant's evals answer its three tools alone, but the agent asked {query?.GetType().Name}.");
        }
    }
}
