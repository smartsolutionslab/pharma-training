using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class EditorialChapterRequestMappings
{
    extension(EditorialChapterRequest request)
    {
        public bool TryToChapterTitle([NotNullWhen(true)] out ChapterTitle? chapterTitle) =>
            ChapterTitle.TryFrom(request.Title, out chapterTitle);

        public bool TryToMarkdownText([NotNullWhen(true)] out MarkdownText? markdownText) =>
            MarkdownText.TryFrom(request.Text, out markdownText);

        public bool TryToBlobReference([NotNullWhen(true)] out BlobReference? blobReference) =>
            BlobReference.TryFrom(request.File, out blobReference);

        public bool TryToVideoDuration([NotNullWhen(true)] out VideoDuration? videoDuration) =>
            VideoDuration.TryFrom(request.DurationSeconds, out videoDuration);
    }
}
