using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: a course version's description as Editorial sent it, guarded as Catalog's consumer guarded it: never blank, never
/// longer than Editorial allows, never holding a NUL character, and otherwise kept as sent, untrimmed.
/// </summary>
public class CourseDescriptionTests
{
    [Fact]
    public void A_description_holds_its_value_as_editorial_sent_it()
    {
        var description = CourseDescription.From(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. ");

        description.Value.ShouldBe(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. ");
        description.ShouldBe(CourseDescription.From(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. "));
    }

    [Fact]
    public void The_longest_description_is_as_long_as_editorial_allows() =>
        CourseDescription.MaxLength.ShouldBe(500);

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void A_description_of_one_up_to_as_many_characters_as_editorial_allows_is_kept(int length)
    {
        var value = new string(' ', length - 1) + "a";

        CourseDescription.From(value).Value.ShouldBe(value);
    }

    [Fact]
    public void A_description_longer_than_editorial_allows_is_refused() =>
        Should.Throw<GuardException>(() => CourseDescription.From(new string('a', 501)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Hygiene\0in der Apotheke")]
    public void A_missing_or_blank_description_or_one_holding_a_nul_character_is_refused(string? value) =>
        Should.Throw<GuardException>(() => CourseDescription.From(value!));
}
