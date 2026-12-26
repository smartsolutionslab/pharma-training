using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A chapter as the module's endpoints answer it.</summary>
public static class ChapterMappings
{
    /// <summary>
    /// For an EF Core <c>Select</c>, at the stored <paramref name="position"/>, which the Domain does not hold and only
    /// Infrastructure can read. It names each member it needs, never the chapter as a whole: that would select its
    /// extracted text too.
    /// </summary>
    public static Expression<Func<Chapter, EditorialChapterDto>> ToDtoExpression(Expression<Func<Chapter, int>> position) =>
        chapter => new EditorialChapterDto(
            chapter.Id.Value,
            position.Compile()(chapter),
            chapter.Title.Value,
            chapter.Kind.ToDto(),
            chapter.Text == null ? null : chapter.Text.Value,
            chapter.File == null ? null : chapter.File.Value,
            chapter.Duration == null ? null : chapter.Duration.Value,
            PdfTextExtractionMappings.PdfTextOf(chapter.Kind, chapter.Extraction));
}
