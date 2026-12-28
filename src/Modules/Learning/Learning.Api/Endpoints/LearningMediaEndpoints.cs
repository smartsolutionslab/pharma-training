using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.DTOs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>
/// A chapter's PDF or video for the learner (#41): a fifteen-minute read URL on Learning's own copy, for a caller with a
/// session on a version that holds the chapter. Open to every signed-in person, like the sessions; the learner is always
/// the token's subject.
/// </summary>
public sealed class LearningMediaEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet("/media/{chapterId}", ReadAsync).RequireAuthorization();
    }

    private static async Task<Results<Ok<LearningMediaUrlDto>, ProblemHttpResult>> ReadAsync(
        ChapterIdentifier chapterId,
        LearningCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        return (await dispatcher.QueryAsync(caller.ToGetChapterMedia(chapterId), cancellationToken)).ToHttpResult();
    }
}
