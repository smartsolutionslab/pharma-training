using System.Security.Claims;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApproveQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.EditQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor adds, edits, removes and approves the questions of a draft; the approver, and the editor of a question
/// whose approval an edit resets, is the caller. What the caller
/// got wrong is refused before it becomes a value object, whose factory would throw on it; the empty Guid is no
/// version, question or chapter.
/// </summary>
public sealed class QuestionEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost(
            "/course-versions/{id:guid}/questions",
            async (Guid id, EditorialQuestionRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // A question has no resource of its own: its location is the version that holds it.
                string Location(Guid question) => CourseVersionEndpoints.Location(id);

                if (id == Guid.Empty) return CourseVersionFailures.NotFound(id).ToProblem();

                return Drafted(id, request) switch
                {
                    ApiError error => error.ToProblem(),
                    DraftedQuestion drafted => (await dispatcher.SendAsync(
                        new AddQuestion(id.ToCourseVersionIdentifier(), drafted),
                        cancellationToken)).ToCreatedHttpResult(Location),
                };
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPut(
            "/course-versions/{id:guid}/questions/{questionId:guid}",
            async (Guid id, Guid questionId, EditorialQuestionRequest request, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (Unknown(id, questionId) is { } unknown) return unknown.ToProblem();

                if (EditorialCaller.PersonOf(user) is not { } editor)
                {
                    return CourseVersionFailures.IdentityIncomplete().ToProblem();
                }

                EditQuestion Edit(DraftedQuestion drafted) => new(
                    id.ToCourseVersionIdentifier(),
                    questionId.ToQuestionIdentifier(),
                    drafted,
                    editor);

                return Drafted(id, request) switch
                {
                    ApiError error => error.ToProblem(),
                    DraftedQuestion drafted => (await dispatcher.SendAsync(
                        Edit(drafted),
                        cancellationToken)).ToHttpResult(),
                };
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapDelete(
            "/course-versions/{id:guid}/questions/{questionId:guid}",
            async (Guid id, Guid questionId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (Unknown(id, questionId) is { } unknown) return unknown.ToProblem();

                return (await dispatcher.SendAsync(
                    new RemoveQuestion(id.ToCourseVersionIdentifier(), questionId.ToQuestionIdentifier()),
                    cancellationToken)).ToHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPost(
            "/course-versions/{id:guid}/questions/{questionId:guid}/approve",
            async (Guid id, Guid questionId, ClaimsPrincipal user, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (Unknown(id, questionId) is { } unknown) return unknown.ToProblem();

                if (EditorialCaller.PersonOf(user) is not { } approver)
                {
                    return CourseVersionFailures.IdentityIncomplete().ToProblem();
                }

                if (EditorialCaller.NameOf(user) is not { } approverName)
                {
                    return CourseVersionFailures.ReviewerNameMissing().ToProblem();
                }

                var command = new ApproveQuestion(
                    id.ToCourseVersionIdentifier(),
                    questionId.ToQuestionIdentifier(),
                    approver,
                    approverName);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);
    }

    /// <summary>The empty Guid is no version's and no question's id: not found, before anything is loaded.</summary>
    private static ApiError? Unknown(
        Guid id,
        Guid questionId)
    {
        if (id == Guid.Empty) return CourseVersionFailures.NotFound(id);

        if (questionId == Guid.Empty) return CourseVersionFailures.UnknownQuestion(id, questionId);

        return null;
    }

    /// <summary>
    /// The question the caller sent, as values, or what the caller got wrong in it. The binder leaves a property the
    /// body lacks null or 0, whatever the record says: a missing chapter is the empty Guid, a missing type is no type.
    /// </summary>
    private static Result<DraftedQuestion> Drafted(
        Guid id,
        EditorialQuestionRequest request)
    {
        if (request.ChapterId == Guid.Empty) return CourseVersionFailures.UnknownChapter(id, request.ChapterId);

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

        return new DraftedQuestion(text, request.Type.ToDomain(), request.ToChapterIdentifier(), drafted);
    }
}
