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
}
