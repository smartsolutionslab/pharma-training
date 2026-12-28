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

        public ChapterIdentifier ToChapterIdentifier() => ChapterIdentifier.From(request.ChapterId);
    }
}
