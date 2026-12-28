using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetTestBlueprint;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetCourseDescription;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReorderChapters;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.EditQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApplyAiTestDraft;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApproveQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.DraftNextVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.PublishCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveThumbnail;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RetireCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReturnToDraft;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SubmitForReview;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersionReturns;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ReviewContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The course version routes: what the route names, already bound as Editorial's own values, becomes the use case's
/// request, with what the endpoint checked of the body and the caller where it records one.
/// </summary>
public static class CourseVersionRouteMappings
{
    extension(CourseVersionIdentifier version)
    {
        public GetCourseVersion ToGetCourseVersion() => new(version);

        public ListCourseVersionReturns ToListCourseVersionReturns(
            Page page,
            PageSize pageSize) => new(version, page, pageSize);

        public ReviewContent ToReviewContent() => new(version);

        public ApplyAiTestDraft ToApplyAiTestDraft() => new(version);

        public DraftNextVersion ToDraftNextVersion(EditorialCaller caller) => new(version, caller.ToPersonIdentifier());

        public SubmitForReview ToSubmitForReview(EditorialCaller caller) => new(version, caller.ToPersonIdentifier());

        public PublishCourseVersion ToPublishCourseVersion(EditorialCaller caller) =>
            new(version, caller.ToPersonIdentifier());

        public RetireCourseVersion ToRetireCourseVersion(EditorialCaller caller) => new(
            version,
            caller.ToPersonIdentifier());

        public ReturnToDraft ToReturnToDraft(
            EditorialCaller caller,
            ReviewerName name,
            ReturnReason reason) => new(version, caller.ToPersonIdentifier(), name, reason);

        public RemoveThumbnail ToRemoveThumbnail() => new(version);

        public RemoveChapter ToRemoveChapter(ChapterIdentifier chapter) => new(version, chapter);

        public RemoveQuestion ToRemoveQuestion(QuestionIdentifier question) => new(version, question);

        public ApproveQuestion ToApproveQuestion(
            QuestionIdentifier question,
            EditorialCaller caller,
            ReviewerName name) => new(version, question, caller.ToPersonIdentifier(), name);

        public SetCourseDescription ToSetCourseDescription(CourseDescription description) => new(version, description);

        public SetThumbnail ToSetThumbnail(BlobReference file) => new(version, file);

        public SetTestBlueprint ToSetTestBlueprint(
            TestBlueprint blueprint,
            EditorialCaller caller) => new(version, blueprint, caller.ToPersonIdentifier());

        public AddQuestion ToAddQuestion(DraftedQuestion drafted) => new(version, drafted);

        public EditQuestion ToEditQuestion(
            QuestionIdentifier question,
            DraftedQuestion drafted,
            EditorialCaller caller) => new(version, question, drafted, caller.ToPersonIdentifier());

        public ReorderChapters ToReorderChapters(IReadOnlyList<ChapterIdentifier> order) => new(version, order);
    }
}
