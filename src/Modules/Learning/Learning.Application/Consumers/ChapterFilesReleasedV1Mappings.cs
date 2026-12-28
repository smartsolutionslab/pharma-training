using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="ChapterFilesReleasedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ChapterFilesReleasedV1Mappings
{
    extension(ChapterFilesReleasedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }

    extension(ReleasedChapterFileV1 file)
    {
        public ChapterIdentifier ToChapterIdentifier() => ChapterIdentifier.From(file.ChapterId);

        public ChapterKind ToChapterKind() => file.Kind switch
        {
            ChapterKindV1.Pdf => ChapterKind.Pdf,
            ChapterKindV1.Video => ChapterKind.Video,
            _ => throw new InvalidOperationException($"Chapter kind {file.Kind} has no file."),
        };
    }
}
