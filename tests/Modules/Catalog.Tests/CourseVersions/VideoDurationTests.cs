using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>#728: the required viewing length of a video chapter in seconds, as Editorial published it. Catalog's consumer never refused one, so none is refused here.</summary>
public class VideoDurationTests
{
    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Any_value_is_kept(int value) =>
        VideoDuration.From(value).Value.ShouldBe(value);

    [Fact]
    public void Two_of_the_same_value_are_equal() =>
        VideoDuration.From(24).ShouldBe(VideoDuration.From(24));
}
