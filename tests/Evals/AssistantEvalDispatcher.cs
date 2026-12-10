using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The dispatcher the assistant's queries are sent through in the evals: each request goes to the module's own
/// handler, which reaches Editorial, Compliance and Catalog through <see cref="AssistantEvalModules"/>, the example's
/// fakes of their records, and stays in the pharmacy the example's run selected (<see cref="AssistantRun"/>, #684).
/// Every tool the agent called is kept by name, in the order it called them. A command, or a query the evals do not
/// know, fails the run: the command <c>assign_course</c> runs only once the user confirmed it in the panel, which no
/// eval does.
/// </summary>
public sealed class AssistantEvalDispatcher(
    IReadOnlyList<AssistantCoursePassageDto> passages,
    AssistantRun run) : IDispatcher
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
                return (TResult)(object)await new ListMyOpenCoursesHandler(run, modules).HandleAsync(
                    mine,
                    cancellationToken);
            case ListTeamOverdueCourses team:
                toolsCalled.Add(AssistantExamples.ListTeamOverdueCoursesTool);
                return (TResult)(object)await new ListTeamOverdueCoursesHandler(run, modules).HandleAsync(
                    team,
                    cancellationToken);
            case ListCourses courses:
                toolsCalled.Add(AssistantExamples.ListCoursesTool);
                return (TResult)(object)await new ListCoursesHandler(modules).HandleAsync(
                    courses,
                    cancellationToken);
            default:
                throw new InvalidOperationException($"The assistant's evals answer its four queries alone, but the agent asked {query?.GetType().Name}.");
        }
    }
}
