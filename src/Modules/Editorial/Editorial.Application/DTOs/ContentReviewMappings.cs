using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A checked content review as the module's endpoints answer it.</summary>
public static class ContentReviewMappings
{
    extension(ContentReview review)
    {
        public EditorialContentReviewDto ToDto()
        {
            Ensure.That(review).IsNotNull();
            return new EditorialContentReviewDto(
                [.. review.Reviewed.Select(chapter => chapter.Value)],
                [.. review.Hints.Select(hint => hint.ToDto())],
                [.. review.LeftOutChapters.Select(chapter => chapter.Value)],
                [.. review.TruncatedChapters.Select(chapter => chapter.Value)]);
        }
    }
}
