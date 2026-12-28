using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class EditorialQuestionRequestMappings
{
    extension(EditorialQuestionRequest request)
    {
        public bool TryToQuestionText([NotNullWhen(true)] out QuestionText? questionText) =>
            QuestionText.TryFrom(request.Text, out questionText);

        /// <summary>
        /// The chapter the question asks about. A body that names none binds the empty Guid, which is no chapter: the
        /// factory's guard throws on it, which the host answers with 400 <c>invalid-argument</c>.
        /// </summary>
        public ChapterIdentifier ToChapterIdentifier() => ChapterIdentifier.From(request.ChapterId);
    }
}
