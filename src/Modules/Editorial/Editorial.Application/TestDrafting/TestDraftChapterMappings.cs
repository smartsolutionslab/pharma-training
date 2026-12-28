using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.TestDrafting;

/// <summary>A chapter of an AI test draft as the prompt shows it to the model.</summary>
public static class TestDraftChapterMappings
{
    extension(TestDraftChapter chapter)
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
    private static string SourceOf(TestDraftSource source) => source switch
    {
        TestDraftSource.Text => "text",
        TestDraftSource.Pdf => "pdf",
        _ => throw new UnreachableException($"No chapter's text comes from {source}."),
    };
}
