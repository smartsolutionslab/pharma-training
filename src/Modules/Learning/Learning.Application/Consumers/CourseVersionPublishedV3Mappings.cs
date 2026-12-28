using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="CourseVersionPublishedV3"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionPublishedV3Mappings
{
    extension(CourseVersionPublishedV3 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() =>
            CourseVersionIdentifier.From(message.CourseVersionId);

        /// <summary>Where Learning keeps its own copy of the version's content document.</summary>
        public BlobName ToContentBlobName() =>
            BlobName.From($"course-versions/{message.CourseVersionId:D}/content-{message.Content.Sha256}.json");

        /// <summary>Learning's copy of the version, with the chapters of its content document.</summary>
        public CourseVersionCopy ToCourseVersionCopy(CourseVersionContentV1 document)
        {
            var version = message.ToCourseVersionIdentifier();
            return new CourseVersionCopy
            {
                Id = version,
                CourseId = CourseIdentifier.From(message.CourseId),
                VersionNumber = CourseVersionNumber.From(message.VersionNumber),
                Chapters = [.. document.Chapters.Select(chapter => ToChapterCopy(chapter, version))],
            };
        }
    }

    private static CourseVersionChapterCopy ToChapterCopy(
        CourseChapterV1 chapter,
        CourseVersionIdentifier version) =>
        new()
        {
            CourseVersionId = version,
            ChapterId = ChapterIdentifier.From(chapter.ChapterId),
            Position = ChapterPosition.From(chapter.Position),
            Kind = ToKind(chapter.Kind),
            VideoDurationSeconds = ToVideoDuration(chapter),
        };

    /// <summary>Only a video has a length; a stray one on another kind is not read.</summary>
    private static VideoDuration? ToVideoDuration(CourseChapterV1 chapter) =>
        chapter is { Kind: ChapterKindV1.Video, VideoDurationSeconds: { } seconds } ? VideoDuration.From(seconds) : null;

    private static ChapterKind ToKind(ChapterKindV1 kind) => kind switch
    {
        ChapterKindV1.Text => ChapterKind.Text,
        ChapterKindV1.Pdf => ChapterKind.Pdf,
        ChapterKindV1.Video => ChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in Learning."),
    };
}
