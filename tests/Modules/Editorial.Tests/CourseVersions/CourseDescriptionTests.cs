using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #503: a course's description, the teaser a course card shows: 1 to 500 characters of plain text, not blank, line
/// breaks and tabs allowed, counted before trimming as a title is, and stored trimmed. <see cref="CourseDescription.TryFrom"/>
/// agrees with <see cref="CourseDescription.From"/> on every value.
/// </summary>
public class CourseDescriptionTests
{
    public static TheoryData<string> Refused { get; } =
    [
        string.Empty,
        "   ",
        "\n\t",
        new string('a', 501),
        " " + new string('a', 499) + " ",
        "Hände\0waschen",
        "Hände \u202Ewaschen",
        "Hände\u200Bwaschen",
        "Hände\u2028waschen",
        "Hände\uE000waschen",
        "Hände \uD800waschen",
        "Hände waschen\uDC00",
        "Hände\u0007waschen",
    ];

    public static TheoryData<string, string> Accepted { get; } = new()
    {
        { "a", "a" },
        { new string('a', 500), new string('a', 500) },
        { "  Saubere Hände in der Apotheke.  ", "Saubere Hände in der Apotheke." },
        { "Erster Absatz.\n\nZweiter Absatz.", "Erster Absatz.\n\nZweiter Absatz." },
        { "Erster Absatz.\r\n\r\nZweiter Absatz.", "Erster Absatz.\r\n\r\nZweiter Absatz." },
        { "Punkt\tmit Tabulator", "Punkt\tmit Tabulator" },
        { "Hygiene 🧼 für alle", "Hygiene 🧼 für alle" },
    };

    [Fact]
    public void A_description_is_at_most_five_hundred_characters()
    {
        CourseDescription.MaxLength.ShouldBe(500);
    }

    [Theory]
    [MemberData(nameof(Accepted))]
    public void A_plain_text_of_one_to_five_hundred_characters_is_a_description_stored_trimmed(
        string value,
        string stored)
    {
        CourseDescription.From(value).Value.ShouldBe(stored);
        CourseDescription.TryFrom(value, out var description).ShouldBeTrue();
        description.ShouldNotBeNull().Value.ShouldBe(stored);
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void A_blank_too_long_or_not_plain_text_is_no_description(string value)
    {
        Should.Throw<GuardException>(() => CourseDescription.From(value));
        CourseDescription.TryFrom(value, out var description).ShouldBeFalse();
        description.ShouldBeNull();
    }

    [Fact]
    public void Null_is_no_description()
    {
        Should.Throw<GuardException>(() => CourseDescription.From(null!));
        CourseDescription.TryFrom(null, out var description).ShouldBeFalse();
        description.ShouldBeNull();
    }

    /// <summary>The length counts before trimming, as <see cref="CourseTitle"/>'s does, and as the form's zod schema counts.</summary>
    [Fact]
    public void Five_hundred_characters_with_the_spaces_around_them_are_too_many_although_trimmed_they_would_fit()
    {
        var padded = "  " + new string('a', 499);

        padded.Length.ShouldBe(501);
        CourseDescription.TryFrom(padded, out _).ShouldBeFalse();
        Should.Throw<GuardException>(() => CourseDescription.From(padded));
    }

    [Fact]
    public void Two_descriptions_of_the_same_text_are_equal()
    {
        CourseDescription.From("Saubere Hände.").ShouldBe(CourseDescription.From(" Saubere Hände. "));
    }
}
