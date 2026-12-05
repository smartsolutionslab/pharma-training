using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;

public static class CourseVersionMappings
{
    extension(CourseVersion version)
    {
        /// <summary>The course as listed; <paramref name="thumbnailUrl"/> is the URL the handler signed, if any.</summary>
        public CatalogCourseDto ToCatalogCourseDto(Uri? thumbnailUrl)
        {
            Ensure.That(version).IsNotNull();

            return new CatalogCourseDto(
                version.CourseId,
                version.Id,
                version.VersionNumber,
                version.Title,
                version.ValidityMonths,
                version.Description,
                thumbnailUrl);
        }

        /// <summary>The version as read; <paramref name="thumbnailUrl"/> is the URL the handler signed, if any.</summary>
        public CatalogCourseVersionDto ToCatalogCourseVersionDto(
            CatalogCourseVersionStatus status,
            Uri? thumbnailUrl)
        {
            Ensure.That(version).IsNotNull();

            return new CatalogCourseVersionDto(
                version.CourseId,
                version.Id,
                version.VersionNumber,
                version.Title,
                version.ValidityMonths,
                status == CatalogCourseVersionStatus.Retired,
                status,
                [.. version.Chapters.OrderBy(chapter => chapter.Position).ThenBy(chapter => chapter.ChapterId).Select(ToCatalogChapterDto)],
                version.Description,
                thumbnailUrl);
        }
    }

    private static CatalogChapterDto ToCatalogChapterDto(CourseChapter chapter) =>
        new(
            chapter.ChapterId,
            chapter.Position,
            chapter.Title,
            ToCatalogChapterKind(chapter.Kind),
            chapter.VideoDurationSeconds,
            chapter.Text);

    private static CatalogChapterKind ToCatalogChapterKind(ChapterKind kind) => kind switch
    {
        ChapterKind.Text => CatalogChapterKind.Text,
        ChapterKind.Pdf => CatalogChapterKind.Pdf,
        ChapterKind.Video => CatalogChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in the catalog's answers."),
    };
}
