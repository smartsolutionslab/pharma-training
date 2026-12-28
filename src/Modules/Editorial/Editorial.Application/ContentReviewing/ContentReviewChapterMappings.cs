using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentReviewing;

/// <summary>A chapter of an AI content review as the prompt shows it to the model.</summary>
public static class ContentReviewChapterMappings
{
    extension(ContentReviewChapter chapter)
    {
        public PromptChapterDto ToPromptChapterDto()
        {
            Ensure.That(chapter).IsNotNull();

            return new PromptChapterDto(
                chapter.Number.Value,
                chapter.Title.Value,
                SourceOf(chapter.Source),
                chapter.Text.Value);
        }
    }

    /// <summary>The source as the instruction names it.</summary>
    private static string SourceOf(ContentReviewSource source) => source switch
    {
        ContentReviewSource.Text => "text",
        ContentReviewSource.Pdf => "pdf",
        _ => throw new UnreachableException($"No reviewed chapter's text comes from {source}."),
    };
}
