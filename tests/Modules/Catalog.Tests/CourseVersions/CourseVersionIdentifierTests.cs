using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>#728: an identity Editorial minted, kept as Catalog's consumer accepted it: any Guid but the empty one.</summary>
public class CourseVersionIdentifierTests
{
    [Fact]
    public void An_identifier_holds_the_guid_it_was_given()
    {
        var value = Guid.CreateVersion7();

        var identifier = CourseVersionIdentifier.From(value);

        identifier.Value.ShouldBe(value);
        identifier.ToString().ShouldBe(value.ToString());
        identifier.ShouldBe(CourseVersionIdentifier.From(value));
    }

    [Fact]
    public void Two_identifiers_of_different_guids_differ() =>
        CourseVersionIdentifier.From(Guid.CreateVersion7()).ShouldNotBe(CourseVersionIdentifier.From(Guid.CreateVersion7()));

    [Fact]
    public void An_empty_guid_is_not_an_identifier() =>
        Should.Throw<GuardException>(() => CourseVersionIdentifier.From(Guid.Empty));

    [Fact]
    public void An_identifier_is_read_from_the_text_of_its_guid()
    {
        var value = Guid.CreateVersion7();

        CourseVersionIdentifier.TryParse(value.ToString(), null, out var identifier).ShouldBeTrue();

        identifier.ShouldBe(CourseVersionIdentifier.From(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_text_that_is_no_guid_or_the_empty_one_is_no_identifier(string? text) =>
        CourseVersionIdentifier.TryParse(text, null, out _).ShouldBeFalse();
}
