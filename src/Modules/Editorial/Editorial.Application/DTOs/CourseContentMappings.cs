using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>The passages a search of published course content found, as the module's endpoint answers them.</summary>
public static class CourseContentMappings
{
    extension(FoundCourseContent found)
    {
        public EditorialCourseContentPassageDto ToEditorialCourseContentPassageDto()
        {
            Ensure.That(found).IsNotNull();
            return new EditorialCourseContentPassageDto(
                found.Course.Value,
                found.Version.Value,
                found.Chapter.Value,
                found.CourseTitle.Value,
                found.ChapterTitle.Value,
                found.Text.Value);
        }
    }

    extension(IReadOnlyList<FoundCourseContent> hits)
    {
        /// <summary>The hits in their order, nearest first.</summary>
        public EditorialCourseContentSearchDto ToEditorialCourseContentSearchDto()
        {
            Ensure.That(hits).IsNotNull();
            return new EditorialCourseContentSearchDto([.. hits.Select(hit => hit.ToEditorialCourseContentPassageDto())]);
        }
    }
}
