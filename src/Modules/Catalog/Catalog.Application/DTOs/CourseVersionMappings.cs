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
                version.CourseId.Value,
                version.Id.Value,
                version.VersionNumber.Value,
                version.Title.Value,
                version.ValidityMonths.Value,
                version.Description?.Value,
                thumbnailUrl);
        }

        /// <summary>The version as read; <paramref name="thumbnailUrl"/> is the URL the handler signed, if any.</summary>
        public CatalogCourseVersionDto ToCatalogCourseVersionDto(
            CatalogCourseVersionStatus status,
            Uri? thumbnailUrl)
        {
            Ensure.That(version).IsNotNull();

            var chapters = version.Chapters
                .OrderBy(chapter => chapter.Position.Value)
                .ThenBy(chapter => chapter.Id.Value)
                .Select(ToCatalogChapterDto);
            return new CatalogCourseVersionDto(
                version.CourseId.Value,
                version.Id.Value,
                version.VersionNumber.Value,
                version.Title.Value,
                version.ValidityMonths.Value,
                status == CatalogCourseVersionStatus.Retired,
                status,
                [.. chapters],
                version.Description?.Value,
                thumbnailUrl);
        }
    }

    private static CatalogChapterDto ToCatalogChapterDto(CourseChapter chapter) =>
        new(
            chapter.Id.Value,
            chapter.Position.Value,
            chapter.Title.Value,
            ToCatalogChapterKind(chapter.Kind),
            chapter.VideoDurationSeconds?.Value,
            chapter.Text?.Value);

    private static CatalogChapterKind ToCatalogChapterKind(ChapterKind kind) => kind switch
    {
        ChapterKind.Text => CatalogChapterKind.Text,
        ChapterKind.Pdf => CatalogChapterKind.Pdf,
        ChapterKind.Video => CatalogChapterKind.Video,
        _ => throw new InvalidOperationException($"Chapter kind {kind} has no counterpart in the catalog's answers."),
    };
}
