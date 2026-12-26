using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A course version as the module's endpoints answer it, with its chapters and questions numbered in their order.</summary>
public static class CourseVersionMappings
{
    /// <summary>
    /// For an EF Core <c>Select</c>, without a thumbnail URL, which the handler signs. The Domain keeps the order of its
    /// lists without a position, so Infrastructure passes how each stored one is read (#702).
    /// </summary>
    public static Expression<Func<CourseVersion, EditorialCourseVersionDto>> ToDtoExpression(
        Expression<Func<Chapter, int>> chapterPosition,
        Expression<Func<Question, int>> questionPosition,
        Expression<Func<AnswerOption, int>> optionPosition)
    {
        var toChapterDto = ChapterMappings.ToDtoExpression(chapterPosition);
        var toQuestionDto = QuestionMappings.ToDtoExpression(questionPosition, optionPosition);
        return version => new EditorialCourseVersionDto(
            version.Id.Value,
            version.Course.Value,
            version.Number.Value,
            version.Title.Value,
            version.Status.ToDto(),
            version.Chapters.OrderBy(chapterPosition.Compile()).Select(toChapterDto.Compile()).ToList(),
            version.Questions.OrderBy(questionPosition.Compile()).Select(toQuestionDto.Compile()).ToList(),
            version.Blueprint.ToDto(),
            version.Description == null ? null : version.Description.Value,
            null);
    }

    public static Expression<Func<CourseVersion, EditorialCourseVersionSummaryDto>> ToSummaryDtoExpression() =>
        version => new EditorialCourseVersionSummaryDto(
            version.Id.Value,
            version.Course.Value,
            version.Number.Value,
            version.Title.Value,
            version.Status.ToDto());

    extension(EditorialCourseVersionDto version)
    {
        /// <summary>The version with the read URL its handler signed on its thumbnail, or none.</summary>
        public EditorialCourseVersionDto WithThumbnailUrl(Uri? thumbnailUrl)
        {
            Ensure.That(version).IsNotNull();
            return version with { ThumbnailUrl = thumbnailUrl };
        }
    }

    extension(CourseVersion version)
    {
        /// <summary>The version with the read URL its handler signed on its thumbnail, or none; a mapping does no I/O.</summary>
        public EditorialCourseVersionDto ToDto(Uri? thumbnailUrl = null)
        {
            Ensure.That(version).IsNotNull();

            List<EditorialChapterDto> chapters = [.. version.Chapters.Select((chapter, index) =>
                new EditorialChapterDto(
                    chapter.Id.Value,
                    index + 1,
                    chapter.Title.Value,
                    chapter.Kind.ToDto(),
                    chapter.Text?.Value,
                    chapter.File?.Value,
                    chapter.Duration?.Value,
                    PdfTextExtractionMappings.PdfTextOf(chapter)))];
            List<EditorialQuestionDto> questions = [.. version.Questions.Select((question, index) => question.ToDto(index + 1))];
            return new EditorialCourseVersionDto(
                version.Id.Value,
                version.Course.Value,
                version.Number.Value,
                version.Title.Value,
                version.Status.ToDto(),
                chapters,
                questions,
                version.Blueprint.ToDto(),
                version.Description?.Value,
                thumbnailUrl);
        }

        public EditorialCourseVersionSummaryDto ToSummaryDto()
        {
            Ensure.That(version).IsNotNull();

            return new EditorialCourseVersionSummaryDto(
                version.Id.Value,
                version.Course.Value,
                version.Number.Value,
                version.Title.Value,
                version.Status.ToDto());
        }
    }
}
