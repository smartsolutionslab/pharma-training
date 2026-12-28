using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor adds, replaces, removes and reorders the chapters of a draft: Markdown text, or a PDF or video uploaded
/// through a URL the uploads endpoint issued. A replacement resets its questions' approvals in the caller's name. The
/// version and the chapter bind from the route, so an empty or malformed id answers 400 before the body is checked.
/// What the caller got wrong in the body is refused before it becomes a value object, whose factory would throw on it.
/// </summary>
public sealed class ChapterEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost(
            "/course-versions/{id:guid}/chapters",
            async (CourseVersionIdentifier id, EditorialChapterRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                // A chapter has no resource of its own: its location is the version that holds it.
                string Location(Guid chapter) => CourseVersionEndpoints.Location(id.Value);

                return Content(request) switch
                {
                    ApiError error => error.ToProblem(),
                    ChapterContent content => (await AddAsync(
                        id,
                        content,
                        dispatcher,
                        cancellationToken)).ToCreatedHttpResult(chapter => chapter.Value, Location),
                };
            }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPut(
            "/course-versions/{id:guid}/chapters/{chapterId:guid}",
            async (CourseVersionIdentifier id, ChapterIdentifier chapterId, EditorialChapterRequest request, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                Content(request) switch
                {
                    ApiError error => error.ToProblem(),
                    ChapterContent content => (await ReplaceAsync(
                        id,
                        chapterId,
                        content,
                        caller,
                        dispatcher,
                        cancellationToken)).ToHttpResult(),
                }).RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapDelete(
            "/course-versions/{id:guid}/chapters/{chapterId:guid}",
            async (CourseVersionIdentifier id, ChapterIdentifier chapterId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.SendAsync(id.ToRemoveChapter(chapterId), cancellationToken)).ToHttpResult())
            .RequireAuthorization(EditorialPolicyNames.Edit);

        endpoints.MapPut(
            "/course-versions/{id:guid}/chapters/order",
            async (CourseVersionIdentifier id, ReorderEditorialChaptersRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
            {
                if (!request.TryToOrder(out var order)) return CourseVersionFailures.InvalidChapterOrder().ToProblem();

                var command = id.ToReorderChapters(order);
                return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
            }).RequireAuthorization(EditorialPolicyNames.Edit);
    }

    private static async Task<Result<ChapterIdentifier>> AddAsync(
        CourseVersionIdentifier version,
        ChapterContent content,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        content.File is { } file
            ? await dispatcher.SendAsync(content.ToAddFileChapter(version, file), cancellationToken)
            : await dispatcher.SendAsync(content.ToAddTextChapter(version), cancellationToken);

    private static async Task<Result<Unit>> ReplaceAsync(
        CourseVersionIdentifier version,
        ChapterIdentifier chapter,
        ChapterContent content,
        EditorialCaller caller,
        IDispatcher dispatcher,
        CancellationToken cancellationToken) =>
        content.File is { } file
            ? await dispatcher.SendAsync(
                content.ToReplaceFileChapter(version, chapter, file, caller),
                cancellationToken)
            : await dispatcher.SendAsync(content.ToReplaceTextChapter(version, chapter, caller), cancellationToken);

    /// <summary>
    /// The chapter the body describes, checked in order, the first failure answered: its title, its kind (Text when it
    /// names none), no field its kind does not take, then the text of a text chapter, or the file of a PDF or video and
    /// a video's duration. Whether the file was uploaded for this version is the command's to check.
    /// </summary>
    private static Result<ChapterContent> Content(EditorialChapterRequest request)
    {
        if (!request.TryToChapterTitle(out var title)) return CourseVersionFailures.InvalidChapterTitle();

        // A body without a kind binds to Text, the enum's default. The converter also reads numbers, so an undefined one
        // is the caller's mistake, not a bug.
        var kind = request.Kind;
        if (!Enum.IsDefined(kind)) return CourseVersionFailures.InvalidChapterKind();

        var takesText = kind == EditorialChapterRequestKind.Text;
        var takesDuration = kind == EditorialChapterRequestKind.Video;
        if ((request.Text is not null && !takesText) || (request.File is not null && takesText) || (request.DurationSeconds is not null && !takesDuration))
        {
            return CourseVersionFailures.ChapterContentDoesNotMatchKind();
        }

        if (takesText)
        {
            if (!request.TryToMarkdownText(out var text)) return CourseVersionFailures.InvalidChapterText();

            return new ChapterContent(title, ChapterKind.Text, text, null, null);
        }

        if (!request.TryToBlobReference(out var file) || !IsBlobName(file.Value))
        {
            return CourseVersionFailures.InvalidChapterFile();
        }

        VideoDuration? duration = null;
        if (takesDuration && !request.TryToVideoDuration(out duration))
        {
            return CourseVersionFailures.InvalidVideoDuration();
        }

        return new ChapterContent(title, kind.ToDomain(), null, file, duration);
    }

    /// <summary>A name in the module's container: no backslash, and no empty, <c>.</c> or <c>..</c> segment (as <c>BlobName</c> requires).</summary>
    private static bool IsBlobName(string name) =>
        !name.Contains(
            '\\',
            StringComparison.Ordinal) && name.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != "..");
}
