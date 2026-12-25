using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>A chapter of Editorial's content document as Catalog's own; one a value refuses is thrown by its factory.</summary>
internal static class CourseChapterV1Mappings
{
    extension(CourseChapterV1 chapter)
    {
        /// <summary>The chapter as one of <paramref name="version"/>'s.</summary>
        public CourseChapter ToCourseChapter(CourseVersionIdentifier version)
        {
            var id = ChapterIdentifier.From(chapter.ChapterId);
            var position = ChapterPosition.From(chapter.Position);
            var title = ChapterTitle.From(chapter.Title);
            var duration = chapter.VideoDurationSeconds is { } seconds ? VideoDuration.From(seconds) : null;
            var text = chapter.Text is null ? null : ChapterText.From(chapter.Text);
            var file = chapter.File is null ? null : ChapterFile.From(chapter.File);
            return CourseChapter.Of(
                version,
                id,
                position,
                title,
                chapter.Kind.ToChapterKind(),
                duration,
                text,
                file);
        }
    }

    extension(ChapterKindV1 kind)
    {
        public ChapterKind ToChapterKind() => kind switch
        {
            ChapterKindV1.Text => ChapterKind.Text,
            ChapterKindV1.Pdf => ChapterKind.Pdf,
            ChapterKindV1.Video => ChapterKind.Video,
            _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in the catalog."),
        };
    }
}
