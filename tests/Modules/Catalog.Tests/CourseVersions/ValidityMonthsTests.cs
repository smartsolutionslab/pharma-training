using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>#728: how many months a course's certificate stays valid, as Editorial published it. Catalog's consumer never refused one, so none is refused here.</summary>
public class ValidityMonthsTests
{
    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Any_value_is_kept(int value) =>
        ValidityMonths.From(value).Value.ShouldBe(value);

    [Fact]
    public void Two_of_the_same_value_are_equal() =>
        ValidityMonths.From(24).ShouldBe(ValidityMonths.From(24));
}
