using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Catalog;

public class CatalogEventsTests
{
    /// <summary>#547: Catalog asks Editorial for a version's content again by the version's id alone (docs/adr/0054).</summary>
    [Fact]
    public void CatalogCourseVersionContentRequestedV1_survives_the_wire()
    {
        var version = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new CatalogCourseVersionContentRequestedV1(version));

        json.ShouldContain(version.ToString());
    }
}
