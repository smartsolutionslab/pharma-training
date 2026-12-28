using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Editorial's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class EditorialIdMappings
{
    extension(Guid id)
    {
        public ChapterIdentifier ToChapterIdentifier() => ChapterIdentifier.From(id);

        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(id);

        public QuestionIdentifier ToQuestionIdentifier() => QuestionIdentifier.From(id);
    }
}
