using System.Reflection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.ContentIndexing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.ContentIndexing;

/// <summary>
/// #616 (D7): the index of published course content says why every caller of the module's agents may see it, in the
/// words the decision chose; its search is covered end to end by the integration tests.
/// </summary>
public class CourseContentIndexTests
{
    [Fact]
    public void The_index_says_every_signed_in_user_may_read_the_published_versions_it_holds()
    {
        var declared = typeof(CourseContentIndex).GetCustomAttribute<IndexesWhatEveryCallerMaySeeAttribute>();

        declared.ShouldNotBeNull();
        declared.Reason.ShouldBe("Only published course versions; every signed-in user may read a published course");
    }
}
