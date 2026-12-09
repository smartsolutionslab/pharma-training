using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.ContentIndexing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentIndexing;

/// <summary>
/// #616 (D7), #677: the index of published course content says why every caller of the module's agents may see it,
/// in the words the decision chose: the text chapters of published versions alone, never a PDF's extracted text; its
/// search is covered against the database by the Rag tests and end to end by the integration tests.
/// </summary>
public class CourseContentIndexTests
{
    [Fact]
    public void The_index_says_it_holds_only_the_text_chapters_of_published_versions()
    {
        var declared = typeof(CourseContentIndex).GetCustomAttribute<IndexesWhatEveryCallerMaySeeAttribute>();

        declared.ShouldNotBeNull();
        declared.Reason.ShouldBe(
            "Only the text chapters of published course versions, never a PDF's extracted text: every signed-in user may read a published course's text chapters");
    }
}
