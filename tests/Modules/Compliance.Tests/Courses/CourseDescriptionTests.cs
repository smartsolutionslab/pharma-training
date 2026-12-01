using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Courses;

/// <summary>
/// #509: a course version's description as Editorial sent it, kept as sent, untrimmed, as <see cref="CourseTitle"/> is:
/// never blank, never longer than Editorial allows, and never holding a NUL character, which PostgreSQL refuses.
/// </summary>
public class CourseDescriptionTests
{
    [Fact]
    public void A_description_holds_its_value_as_editorial_sent_it()
    {
        var description = CourseDescription.From(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. ");

        description.Value.ShouldBe(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. ");
        description.ToString().ShouldBe(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. ");
        description.ShouldBe(CourseDescription.From(" Hygiene in der Apotheke:\nHände, Flächen, Geräte. "));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(500)]
    public void A_description_of_one_up_to_as_many_characters_as_editorial_allows_is_a_description(int length)
    {
        CourseDescription.MaxLength.ShouldBe(500);

        CourseDescription.From(new string('a', length)).Value.Length.ShouldBe(length);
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
