using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: the Markdown of a text chapter as Editorial published it, kept exactly as Catalog's consumer accepted it: never null and never holding a NUL character, which
/// PostgreSQL refuses, but otherwise as sent, untrimmed, an empty one included, since a stored row is read back through it.
/// </summary>
public class ChapterTextTests
{
    [Theory]
    [InlineData("# Hände\n\nVor jedem Kontakt.")]
    [InlineData(" # Hände\n\nVor jedem Kontakt. ")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_value_is_kept_as_it_was_sent(string value) =>
        ChapterText.From(value).Value.ShouldBe(value);

    [Fact]
    public void Two_of_the_same_value_are_equal() =>
        ChapterText.From("# Hände\n\nVor jedem Kontakt.").ShouldBe(ChapterText.From("# Hände\n\nVor jedem Kontakt."));

    [Theory]
    [InlineData(null)]
    [InlineData("# Hände\n\nVor jedem Kontakt.\0")]
    [InlineData("\0")]
    public void A_missing_value_or_one_holding_a_nul_character_is_refused(string? value) =>
        Should.Throw<GuardException>(() => ChapterText.From(value!));
}
