using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The search of published course content (#616 D8): the passages of the text chapters of published course versions
/// nearest to the question, never a PDF's extracted text (#677), <see cref="DefaultCount"/> unless <c>count</c> says
/// otherwise, for any signed-in user, since any signed-in user may read a published course's text chapters. It answers
/// an object, not a list: at most eight passages, no total, no next page.
/// Each search embeds the question, so each user may search a limited number of times a minute and a day; over it, 429
/// editorial.model-limit-reached and the model is not asked.
/// </summary>
public sealed class CourseContentSearchEndpoints : IEndpoint
{
    public const int DefaultCount = 5;

    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet(
            "/course-content/search",
            async (string? question, int? count, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // What the caller got wrong is refused before it becomes a value, whose factory would throw on it: the
                // question first, then the count.
                if (!question.TryToSearchQuestion(out var asked))
                {
                    return CourseContentFailures.InvalidSearchQuestion().ToProblem();
                }

                if (!(count ?? DefaultCount).TryToSearchCount(out var wanted))
                {
                    return CourseContentFailures.InvalidSearchCount().ToProblem();
                }

                return (await dispatcher.QueryAsync(
                    asked.ToSearchCourseContent(wanted),
                    cancellationToken)).ToHttpResult();
            })
            .RequireAuthorization()
            .RequireUserRateLimit(EditorialModelLimits.ContentSearch);
    }
}
