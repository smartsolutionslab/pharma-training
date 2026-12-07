using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The dispatcher the assistant's tools are sent through in the evals: <see cref="SearchCourseContent"/> is answered
/// here, without Editorial, by one passage naming how many words the question the agent gave the tool has, and every
/// such count is kept with the question it counted. Anything else is a tool the evals do not know yet, and fails the
/// run. (#616 T16 replaces this with the module's three tools over fakes of their records.)
/// </summary>
public sealed class AssistantEvalDispatcher : IDispatcher
{
    private readonly List<AssistantToolCount> counts = [];

    /// <summary>Every count the tool returned, with the text the agent gave it, in the order the agent asked.</summary>
    public IReadOnlyList<AssistantToolCount> Counts => counts;

    /// <summary>How many words a text has, split on white space.</summary>
    public static int WordsIn(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public Task<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"The assistant's evals send no command, but the agent sent {command?.GetType().Name}.");

    public Task<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken)
    {
        if (query is not SearchCourseContent search)
        {
            throw new InvalidOperationException($"The assistant's evals answer SearchCourseContent alone, but the agent asked {query?.GetType().Name}.");
        }

        var words = WordsIn(search.Question);
        if (words == 0)
        {
            Result<AssistantCourseContentDto, ApiError> refused = Failure(AssistantFailures.InvalidQuestion());
            return Task.FromResult((TResult)(object)refused);
        }

        counts.Add(new AssistantToolCount(search.Question, words));

        // Empty ids, so no digits but the count's can be read from the result as a number.
        AssistantCoursePassageDto passage = new(
            Guid.Empty,
            Guid.Empty,
            "Evals",
            "Words",
            $"The question has {words} words.");
        Result<AssistantCourseContentDto, ApiError> found = Success(new AssistantCourseContentDto([passage]));
        return Task.FromResult((TResult)(object)found);
    }
}
