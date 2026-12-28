using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>Drafts the next version where no reviewer is erased, which most tests have no reason to say.</summary>
internal static class CourseVersionDrafts
{
    extension(CourseVersion version)
    {
        public Result<CourseVersion, DomainError> DraftNext(
            CourseVersionIdentifier id,
            PersonIdentifier editor,
            Func<ChapterIdentifier> newChapterId,
            Func<QuestionIdentifier> newQuestionId,
            Func<AnswerOptionIdentifier> newOptionId) =>
            version.DraftNext(id, editor, newChapterId, newQuestionId, newOptionId, new HashSet<PersonIdentifier>());
    }
}
