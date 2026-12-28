using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddFileChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.AddTextChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReplaceFileChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReplaceTextChapter;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// A chapter the body described, checked by the endpoint, as the command that adds or replaces it: a file chapter when
/// it names a file, a text chapter otherwise, whose text the endpoint has checked is there.
/// </summary>
internal static class ChapterContentMappings
{
    extension(ChapterContent content)
    {
        public AddFileChapter ToAddFileChapter(
            CourseVersionIdentifier version,
            BlobReference file) => new(version, content.Title, content.Kind, file, content.Duration);

        public AddTextChapter ToAddTextChapter(CourseVersionIdentifier version) => new(
            version,
            content.Title,
            content.TextOfAText());

        public ReplaceFileChapter ToReplaceFileChapter(
            CourseVersionIdentifier version,
            ChapterIdentifier chapter,
            BlobReference file,
            EditorialCaller caller) =>
            new(version, chapter, content.Title, content.Kind, file, content.Duration, caller.ToPersonIdentifier());

        public ReplaceTextChapter ToReplaceTextChapter(
            CourseVersionIdentifier version,
            ChapterIdentifier chapter,
            EditorialCaller caller) =>
            new(version, chapter, content.Title, content.TextOfAText(), caller.ToPersonIdentifier());

        private MarkdownText TextOfAText() =>
            content.Text ?? throw new InvalidOperationException("A text chapter has its text.");
    }
}
