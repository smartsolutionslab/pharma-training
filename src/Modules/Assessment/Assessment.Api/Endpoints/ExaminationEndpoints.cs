using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;

/// <summary>
/// A learner's examination (story A1): read by its learning session, then an attempt started, answered and submitted
/// by the examination's id. Open to every signed-in person; the learner is always the token's subject, never the body,
/// and another person's examination is not found, since examination ids are derivable. An id that cannot be one, the
/// empty Guid among them, does not bind: the host answers it with 400 <c>invalid-argument</c> before any use case runs.
/// Nothing answered here says which option is right.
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
        LearningSessionIdentifier sessionId,
        AssessmentCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        (await dispatcher.QueryAsync(sessionId.ToGetExaminationBySession(caller), cancellationToken)).ToHttpResult();

    private static async Task<Results<Created<AssessmentAttemptDto>, ProblemHttpResult>> StartAsync(
        ExaminationIdentifier id,
        AssessmentCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var started = await dispatcher.SendAsync(id.ToStartAttempt(caller), cancellationToken);
        return started switch
        {
            ApiError error => error.ToProblem(),
            AttemptIdentifier attempt => await CreatedAsync(id, attempt, caller, dispatcher, cancellationToken),
        };
    }

    /// <summary>
    /// The attempt the start created, by its id, from the examination's view (ADR 0064): a submit that landed since may
    /// have closed it, and the stream is not replayed again for the answer.
    /// </summary>
    private static async Task<Results<Created<AssessmentAttemptDto>, ProblemHttpResult>> CreatedAsync(
        ExaminationIdentifier examination,
        AttemptIdentifier attempt,
        AssessmentCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var read = await dispatcher.QueryAsync(examination.ToGetStartedAttempt(attempt, caller), cancellationToken);
        return read switch
        {
            ApiError error => error.ToProblem(),
            AssessmentStartedAttemptDto started => TypedResults.Created(
                $"/assessment/examinations/by-session/{started.SessionId}",
                started.Attempt),
        };
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AnswerAsync(
        ExaminationIdentifier id,
        QuestionVersionIdentifier questionId,
        AnswerAssessmentQuestionRequest request,
        AssessmentCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        (await dispatcher.SendAsync(
            request.ToAnswerQuestion(id, questionId, caller),
            cancellationToken)).ToNoContentHttpResult();

    private static async Task<Results<Ok<AssessmentAttemptResultDto>, ProblemHttpResult>> SubmitAsync(
        ExaminationIdentifier id,
        AssessmentCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var submitted = await dispatcher.SendAsync(id.ToSubmitAttempt(caller), cancellationToken);
        return submitted switch
        {
            ApiError error => error.ToProblem(),
            AttemptIdentifier attempt => (await dispatcher.QueryAsync(
                id.ToGetAttemptResult(attempt, caller),
                cancellationToken)).ToHttpResult(),
        };
    }
}
