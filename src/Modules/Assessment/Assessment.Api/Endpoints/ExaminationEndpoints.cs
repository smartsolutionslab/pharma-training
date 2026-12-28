using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.AnswerQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.StartAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.SubmitAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetAttemptResult;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationBySession;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetStartedAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;

/// <summary>
/// A learner's examination (story A1): read by its learning session, then an attempt started, answered and submitted
/// by the examination's id. Open to every signed-in person; the learner is always the token's subject, never the body,
/// and another person's examination is not found, since examination ids are derivable. Nothing answered here says
/// which option is right.
/// </summary>
public sealed class ExaminationEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet("/examinations/by-session/{sessionId:guid}", ReadBySessionAsync).RequireAuthorization();

        // 201 with the attempt; its location is the examination read by session, which holds it as the current attempt.
        endpoints.MapPost("/examinations/{id:guid}/attempts", StartAsync).RequireAuthorization();
        endpoints.MapPut(
            "/examinations/{id:guid}/attempts/current/answers/{questionId:guid}",
            AnswerAsync).RequireAuthorization();
        endpoints.MapPost("/examinations/{id:guid}/attempts/current/submit", SubmitAsync).RequireAuthorization();
    }

    private static async Task<Results<Ok<AssessmentExaminationDto>, ProblemHttpResult>> ReadBySessionAsync(
        Guid sessionId,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (AssessmentCaller.PersonOf(user) is not { } learner)
        {
            return ExaminationFailures.IdentityIncomplete().ToProblem();
        }

        // The empty Guid is no session; it is not found like any other.
        if (sessionId == Guid.Empty) return ExaminationFailures.NotFound(sessionId).ToProblem();

        return (await dispatcher.QueryAsync(
            new GetExaminationBySession(sessionId, learner.Value),
            cancellationToken)).ToHttpResult();
    }

    private static async Task<Results<Created<AssessmentAttemptDto>, ProblemHttpResult>> StartAsync(
        Guid id,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (AssessmentCaller.PersonOf(user) is not { } learner)
        {
            return ExaminationFailures.IdentityIncomplete().ToProblem();
        }

        if (id == Guid.Empty) return ExaminationFailures.NotFound(id).ToProblem();

        var started = await dispatcher.SendAsync(
            new StartAttempt(id.ToExaminationIdentifier(), learner),
            cancellationToken);
        return started switch
        {
            ApiError error => error.ToProblem(),
            AttemptIdentifier attempt => await CreatedAsync(id, attempt, learner, dispatcher, cancellationToken),
        };
    }

    /// <summary>
    /// The attempt the start created, by its id, from the examination's view (ADR 0064): a submit that landed since may
    /// have closed it, and the stream is not replayed again for the answer.
    /// </summary>
    private static async Task<Results<Created<AssessmentAttemptDto>, ProblemHttpResult>> CreatedAsync(
        Guid examination,
        AttemptIdentifier attempt,
        PersonIdentifier learner,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var read = await dispatcher.QueryAsync(
            new GetStartedAttempt(examination, attempt.Value, learner.Value),
            cancellationToken);
        return read switch
        {
            ApiError error => error.ToProblem(),
            AssessmentStartedAttemptDto started => TypedResults.Created(
                $"/assessment/examinations/by-session/{started.SessionId}",
                started.Attempt),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AnswerAsync(
        Guid id,
        Guid questionId,
        AnswerAssessmentQuestionRequest request,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (AssessmentCaller.PersonOf(user) is not { } learner)
        {
            return ExaminationFailures.IdentityIncomplete().ToProblem();
        }

        if (id == Guid.Empty) return ExaminationFailures.NotFound(id).ToProblem();

        // An empty answer is refused rather than taken as clearing it: an unanswered question already counts as wrong.
        Ensure.That(request).IsNotNull();
        Ensure.That(request.OptionIds, "optionIds").IsNotNull();
        Ensure.That(request.OptionIds.Count, "optionIds").AtLeast(1);
        Ensure.That(request.OptionIds.Distinct().Count(), "optionIds").Satisfies(
            distinct => distinct == request.OptionIds.Count,
            "each option is chosen once.");
        var answer = new AnswerQuestion(
            id.ToExaminationIdentifier(),
            learner,
            questionId.ToQuestionVersionIdentifier(),
            [.. request.OptionIds.Select(each => each.ToAnswerOptionIdentifier())]);
        return (await dispatcher.SendAsync(answer, cancellationToken)).ToNoContentHttpResult();
    }

    private static async Task<Results<Ok<AssessmentAttemptResultDto>, ProblemHttpResult>> SubmitAsync(
        Guid id,
        ClaimsPrincipal user,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (AssessmentCaller.PersonOf(user) is not { } learner)
        {
            return ExaminationFailures.IdentityIncomplete().ToProblem();
        }

        if (id == Guid.Empty) return ExaminationFailures.NotFound(id).ToProblem();

        var submitted = await dispatcher.SendAsync(
            new SubmitAttempt(id.ToExaminationIdentifier(), learner),
            cancellationToken);
        return submitted switch
        {
            ApiError error => error.ToProblem(),
            AttemptIdentifier attempt => (await dispatcher.QueryAsync(
                new GetAttemptResult(id, attempt.Value, learner.Value),
                cancellationToken)).ToHttpResult(),
        };
    }
}
