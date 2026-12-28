using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor adds, edits, removes and approves the questions of a draft; the approver, and the editor of a question
/// whose approval an edit resets, is the caller. The version and the question bind from the route, so an empty or
/// malformed id answers 400 before anything is loaded. What the caller got wrong in the body is refused before it
/// becomes a value object, whose factory would throw on it; a chapter that is the empty Guid is invalid input too.
/// </summary>
public sealed class QuestionEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost(
            "/course-versions/{id:guid}/questions",
            async (CourseVersionIdentifier id, EditorialQuestionRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // A question has no resource of its own: its location is the version that holds it.
                string Location(Guid question) => CourseVersionEndpoints.Location(id.Value);

                return Drafted(request) switch
                {
                    ApiError error => error.ToProblem(),
                    DraftedQuestion drafted => (await dispatcher.SendAsync(
                        id.ToAddQuestion(drafted),
                        cancellationToken)).ToCreatedHttpResult(question => question.Value, Location),
                };
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPut(
            "/course-versions/{id:guid}/questions/{questionId:guid}",
            async (CourseVersionIdentifier id, QuestionIdentifier questionId, EditorialQuestionRequest request, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                Drafted(request) switch
                {
                    ApiError error => error.ToProblem(),
                    DraftedQuestion drafted => (await dispatcher.SendAsync(
                        id.ToEditQuestion(questionId, drafted, caller),
                        cancellationToken)).ToHttpResult(),
                }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapDelete(
            "/course-versions/{id:guid}/questions/{questionId:guid}",
            async (CourseVersionIdentifier id, QuestionIdentifier questionId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.SendAsync(id.ToRemoveQuestion(questionId), cancellationToken)).ToHttpResult())
            .RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPost(
            "/course-versions/{id:guid}/questions/{questionId:guid}/approve",
            async (CourseVersionIdentifier id, QuestionIdentifier questionId, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (!caller.TryToReviewerName(out var name))
                {
                    return CourseVersionFailures.ReviewerNameMissing().ToProblem();
                }

                var command = id.ToApproveQuestion(questionId, caller, name);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);
    }

    /// <summary>
    /// The question the caller sent, as values, or what the caller got wrong in it. The binder leaves a property the
    /// body lacks null or 0, whatever the record says: a missing chapter is the empty Guid, which is invalid input, and a
    /// missing type is no type.
    /// </summary>
    private static Result<DraftedQuestion> Drafted(EditorialQuestionRequest request)
    {
        // A chapter that is the empty Guid is no chapter: the mapping's factory throws on it, and the host answers 400.
        var chapter = request.ToChapterIdentifier();
        if (!request.TryToQuestionText(out var text)) return CourseVersionFailures.InvalidQuestionText();

        if (!Enum.IsDefined(request.Type)) return CourseVersionFailures.InvalidQuestionType();

        if (request.Options is not { } options || options.Count > DraftedQuestion.MaxOptions || options.Any(option => option is null))
        {
            return CourseVersionFailures.InvalidAnswers();
        }

        List<(AnswerText Text, Correctness Correctness)> drafted = [];
        foreach (var option in options)
        {
            if (!option.TryToAnswerText(out var answer)) return CourseVersionFailures.InvalidAnswerText();

            drafted.Add((answer, option.Correct ? Correctness.Correct : Correctness.Incorrect));
        }

        return new DraftedQuestion(text, request.Type.ToDomain(), chapter, drafted);
    }
}
