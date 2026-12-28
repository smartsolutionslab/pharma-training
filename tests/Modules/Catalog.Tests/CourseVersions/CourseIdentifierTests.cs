using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>#728: an identity Editorial minted, kept as Catalog's consumer accepted it: any Guid but the empty one.</summary>
public class CourseIdentifierTests
{
    [Fact]
    public void An_identifier_holds_the_guid_it_was_given()
    {
        var value = Guid.CreateVersion7();

        var identifier = CourseIdentifier.From(value);

        identifier.Value.ShouldBe(value);
        identifier.ToString().ShouldBe(value.ToString());
        identifier.ShouldBe(CourseIdentifier.From(value));
    }

    [Fact]
    public void Two_identifiers_of_different_guids_differ() =>
        CourseIdentifier.From(Guid.CreateVersion7()).ShouldNotBe(CourseIdentifier.From(Guid.CreateVersion7()));

    [Fact]
    public void An_empty_guid_is_not_an_identifier() =>
        Should.Throw<GuardException>(() => CourseIdentifier.From(Guid.Empty));
}
