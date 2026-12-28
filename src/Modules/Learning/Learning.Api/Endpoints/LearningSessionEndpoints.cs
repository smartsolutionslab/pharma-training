using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReportProgress;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.StartLearningSession;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Queries.GetLearningSession;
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
        endpoints.MapGet("/sessions/{id:guid}", ReadAsync).RequireAuthorization();

        // 200 with the session as stored, whether the report added progress or was older or repeated.
        endpoints.MapPost("/sessions/{id:guid}/progress", ReportProgressAsync).RequireAuthorization();
    }

    private static async Task<Results<Created<LearningSessionDto>, Ok<LearningSessionDto>, ProblemHttpResult>> StartAsync(
        StartLearningSessionRequest request,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (LearningCaller.PersonOf(user) is not { } learner)
        {
            return LearningSessionFailures.IdentityIncomplete().ToProblem();
        }

        // The empty Guid is no version Learning holds; it is not found like any other.
        if (request.CourseVersionId == Guid.Empty)
        {
            return LearningSessionFailures.CourseVersionNotFound(request.CourseVersionId).ToProblem();
        }

        var started = await dispatcher.SendAsync(
            new StartLearningSession(learner, request.ToCourseVersionIdentifier()),
            cancellationToken);
        return started switch
        {
            ApiError error => error.ToProblem(),
            LearningSessionStart start => await ReadStartedAsync(start, learner.Value, dispatcher, cancellationToken),
        };
    }

    /// <summary>201 with the session's location when the call started it, 200 when it resumed one.</summary>
    private static async Task<Results<Created<LearningSessionDto>, Ok<LearningSessionDto>, ProblemHttpResult>> ReadStartedAsync(
        LearningSessionStart start,
        Guid learner,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var read = await dispatcher.QueryAsync(new GetLearningSession(start.Id, learner), cancellationToken);
        return read switch
        {
            ApiError error => error.ToProblem(),
            LearningSessionDto session when start.Created => TypedResults.Created(Location(session), session),
            LearningSessionDto session => TypedResults.Ok(session),
        };
    }

    private static async Task<Results<Ok<LearningSessionDto>, ProblemHttpResult>> ReadAsync(
        Guid id,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (LearningCaller.PersonOf(user) is not { } learner)
        {
            return LearningSessionFailures.IdentityIncomplete().ToProblem();
        }

        return (await dispatcher.QueryAsync(
            new GetLearningSession(id, learner.Value),
            cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Ok<LearningSessionDto>, ProblemHttpResult>> ReportProgressAsync(
        Guid id,
        ReportLearningProgressRequest request,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (LearningCaller.PersonOf(user) is not { } learner)
        {
            return LearningSessionFailures.IdentityIncomplete().ToProblem();
        }

        // The empty Guid is no session; it is not found like any other.
        if (id == Guid.Empty) return LearningSessionFailures.SessionNotFound(id).ToProblem();

        // A missing percent is a failed precondition like one out of range: 400 invalid-argument, never a silent 0.
        Ensure.That(request.Percent.GetValueOrDefault(), "percent").Satisfies(
            _ => request.Percent.HasValue,
            "percent is required.");
        var report = new ReportProgress(
            id.ToLearningSessionIdentifier(),
            learner,
            request.ToChapterIdentifier(),
            request.ToProgressPercent());
        var reported = await dispatcher.SendAsync(report, cancellationToken);
        if (reported is ApiError error) return error.ToProblem();

        return (await dispatcher.QueryAsync(
            new GetLearningSession(id, learner.Value),
            cancellationToken)).ToHttpResult();
    }

    private static string Location(LearningSessionDto session) => $"/learning/sessions/{session.Id}";
}
