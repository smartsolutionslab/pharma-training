using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>#728: an identity Editorial minted, kept as Catalog's consumer accepted it: any Guid but the empty one.</summary>
public class ChapterIdentifierTests
{
    [Fact]
    public void An_identifier_holds_the_guid_it_was_given()
    {
        var value = Guid.CreateVersion7();

        var identifier = ChapterIdentifier.From(value);

        identifier.Value.ShouldBe(value);
        identifier.ToString().ShouldBe(value.ToString());
        identifier.ShouldBe(ChapterIdentifier.From(value));
    }

    [Fact]
    public void Two_identifiers_of_different_guids_differ() =>
        ChapterIdentifier.From(Guid.CreateVersion7()).ShouldNotBe(ChapterIdentifier.From(Guid.CreateVersion7()));

    [Fact]
    public void An_empty_guid_is_not_an_identifier() =>
        Should.Throw<GuardException>(() => ChapterIdentifier.From(Guid.Empty));
}
