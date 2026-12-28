using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: a chapter's title as Editorial published it, kept exactly as Catalog's consumer accepted it: never null and never holding a NUL character, which
/// PostgreSQL refuses, but otherwise as sent, untrimmed, an empty one included, since a stored row is read back through it.
/// </summary>
public class ChapterTitleTests
{
    [Theory]
    [InlineData("Händedesinfektion")]
    [InlineData(" Händedesinfektion ")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_value_is_kept_as_it_was_sent(string value) =>
        ChapterTitle.From(value).Value.ShouldBe(value);

    [Fact]
    public void Two_of_the_same_value_are_equal() =>
        ChapterTitle.From("Händedesinfektion").ShouldBe(ChapterTitle.From("Händedesinfektion"));

    [Theory]
    [InlineData(null)]
    [InlineData("Händedesinfektion\0")]
    [InlineData("\0")]
    public void A_missing_value_or_one_holding_a_nul_character_is_refused(string? value) =>
        Should.Throw<GuardException>(() => ChapterTitle.From(value!));
}
