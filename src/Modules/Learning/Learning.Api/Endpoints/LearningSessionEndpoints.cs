using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>
/// A learner's sessions (stories L1 and L2): start or resume one on a course version, read one's own and report progress
/// on it. Only an active member of any pharmacy, by Learning's copy of the memberships, may start or resume one or report
/// progress on it; a former member still reads their own (docs/adr/0017). The handlers check it, since a membership is
/// no realm role (docs/adr/0003). The learner is always the token's subject, never the body.
/// </summary>
public sealed class LearningSessionEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        // 201 with the session's location when this call started it, 200 when it resumed one not finished yet.
        endpoints.MapPost("/sessions", StartAsync).RequireAuthorization();
        endpoints.MapGet("/sessions/{id}", ReadAsync).RequireAuthorization();

        // 200 with the session as stored, whether the report added progress or was older or repeated.
        endpoints.MapPost("/sessions/{id}/progress", ReportProgressAsync).RequireAuthorization();
    }

    private static async Task<Results<Created<LearningSessionDto>, Ok<LearningSessionDto>, ProblemHttpResult>> StartAsync(
        StartLearningSessionRequest request,
        LearningCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var started = await dispatcher.SendAsync(request.ToStartLearningSession(caller), cancellationToken);
        return started switch
        {
            ApiError error => error.ToProblem(),
            LearningSessionStart start => await ReadStartedAsync(start, caller, dispatcher, cancellationToken),
        };
    }

    /// <summary>201 with the session's location when the call started it, 200 when it resumed one.</summary>
    private static async Task<Results<Created<LearningSessionDto>, Ok<LearningSessionDto>, ProblemHttpResult>> ReadStartedAsync(
        LearningSessionStart start,
        LearningCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var read = await dispatcher.QueryAsync(caller.ToGetLearningSession(start.Id), cancellationToken);
        return read switch
        {
            ApiError error => error.ToProblem(),
            LearningSessionDto session when start.Outcome == SessionStartOutcome.Started => TypedResults.Created(
                Location(session),
                session),
            LearningSessionDto session => TypedResults.Ok(session),
        };
    }

    private static async Task<Results<Ok<LearningSessionDto>, ProblemHttpResult>> ReadAsync(
        LearningSessionIdentifier id,
        LearningCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        return (await dispatcher.QueryAsync(caller.ToGetLearningSession(id), cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Ok<LearningSessionDto>, ProblemHttpResult>> ReportProgressAsync(
        LearningSessionIdentifier id,
        ReportLearningProgressRequest request,
        LearningCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var reported = await dispatcher.SendAsync(request.ToReportProgress(id, caller), cancellationToken);
        if (reported is ApiError error) return error.ToProblem();

        return (await dispatcher.QueryAsync(caller.ToGetLearningSession(id), cancellationToken)).ToHttpResult();
    }

    private static string Location(LearningSessionDto session) => $"/learning/sessions/{session.Id}";
}
