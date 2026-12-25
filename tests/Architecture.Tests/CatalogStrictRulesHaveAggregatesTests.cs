namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// #728: <c>CatalogHoldsNoPrimitives</c> and <c>CatalogAggregatesHaveNoPublicSetters</c> start from the Catalog module's
/// aggregate roots. Without any they pass by finding nothing to check, so this pins that Catalog has its three aggregates,
/// each over its <c>…Identifier</c>, and that their chapters are entities over theirs.
/// </summary>
public class CatalogStrictRulesHaveAggregatesTests
{
    private const string Module = "SmartSolutionsLab.PharmaTraining.Modules.Catalog.";

    private const string CourseVersions = "SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions";

    private const string AggregateRoot = "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.AggregateRoot`1";

    private const string Entity = "SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain.Entity`1";

    [Theory]
    [InlineData("CourseVersion")]
    [InlineData("CourseVersionRetirement")]
    [InlineData("CourseVersionThumbnail")]
    public void A_catalog_aggregate_is_an_aggregate_root_over_the_course_versions_identifier(string name)
    {
        var type = CatalogType(name);

        var identifier = IdentifierOf(
            type,
            AggregateRoot);

        identifier.ShouldNotBeNull($"{type.FullName} derives from {type.BaseType} and not from AggregateRoot<>.");
        identifier.Name.ShouldEndWith("Identifier");
        identifier.FullName.ShouldBe($"{CourseVersions}.CourseVersionIdentifier");
    }

    [Fact]
    public void A_catalog_chapter_is_an_entity_over_the_chapters_identifier()
    {
        var type = CatalogType("CourseChapter");

        var identifier = IdentifierOf(
            type,
            Entity);

        identifier.ShouldNotBeNull($"{type.FullName} derives from {type.BaseType} and not from Entity<>.");
        identifier.FullName.ShouldBe($"{CourseVersions}.ChapterIdentifier");
        IdentifierOf(
            type,
            AggregateRoot).ShouldBeNull($"{type.FullName} is an entity inside CourseVersion, not an aggregate root.");
    }

    private static Type CatalogType(string name) =>
        ArchitectureModel.Load().ModuleAssemblies
            .Where(assembly => assembly.GetName().Name!.StartsWith(Module, StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .Single(type => type.Namespace == CourseVersions && type.Name == name);

    /// <summary>The type argument of the generic base class named, found as the rules find aggregate roots; null when none.</summary>
    private static Type? IdentifierOf(
        Type type,
        string genericBase)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition().FullName == genericBase)
            {
                return current.GetGenericArguments()[0];
            }
        }

        return null;
    }
}
