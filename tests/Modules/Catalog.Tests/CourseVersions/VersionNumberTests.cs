using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: a course version's number as Editorial gave it. Catalog's consumer never refused one, so none is refused here,
/// and versions order by it: a course's current version is its highest.
/// </summary>
public class VersionNumberTests
{
    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void Any_number_is_kept(int value) =>
        VersionNumber.From(value).Value.ShouldBe(value);

    [Fact]
    public void Two_of_the_same_number_are_equal() =>
        VersionNumber.From(3).ShouldBe(VersionNumber.From(3));

    [Fact]
    public void A_higher_number_is_greater()
    {
        var lower = VersionNumber.From(2);
        var higher = VersionNumber.From(3);

        (higher > lower).ShouldBeTrue();
        (higher >= lower).ShouldBeTrue();
        (lower < higher).ShouldBeTrue();
        (lower <= higher).ShouldBeTrue();
        (lower > higher).ShouldBeFalse();
        (lower >= higher).ShouldBeFalse();
        (higher < lower).ShouldBeFalse();
        (higher <= lower).ShouldBeFalse();
    }

    [Fact]
    public void The_same_number_is_neither_greater_nor_less()
    {
        var number = VersionNumber.From(3);
        var same = VersionNumber.From(3);

        (number > same).ShouldBeFalse();
        (number < same).ShouldBeFalse();
        (number >= same).ShouldBeTrue();
        (number <= same).ShouldBeTrue();
    }

    [Fact]
    public void Numbers_compare_by_their_value()
    {
        VersionNumber.From(2).CompareTo(VersionNumber.From(3)).ShouldBeLessThan(0);
        VersionNumber.From(3).CompareTo(VersionNumber.From(2)).ShouldBeGreaterThan(0);
        VersionNumber.From(3).CompareTo(VersionNumber.From(3)).ShouldBe(0);
    }

    [Fact]
    public void A_number_is_greater_than_none() =>
        VersionNumber.From(int.MinValue).CompareTo(null).ShouldBeGreaterThan(0);

    [Fact]
    public void Numbers_sort_by_their_value()
    {
        VersionNumber[] numbers = [VersionNumber.From(3), VersionNumber.From(1), VersionNumber.From(2)];

        numbers.Order().Select(number => number.Value).ShouldBe([1, 2, 3]);
    }
}
