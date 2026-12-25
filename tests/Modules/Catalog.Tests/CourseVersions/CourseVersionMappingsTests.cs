using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #509: the mappings stay pure: the description is the version's, and the thumbnail's URL is whatever the handler
/// signed, passed in, never looked up.
/// </summary>
public class CourseVersionMappingsTests
{
    private static readonly Uri Signed = new("https://catalog.blob.example/catalog/course-versions/x/thumbnail.png?sp=r&sig=signed");

    [Fact]
    public void A_listed_course_carries_its_versions_description_and_the_signed_url_given()
    {
        var version = Version("Hygiene in der Apotheke.");

        var dto = version.ToCatalogCourseDto(Signed);

        var expected = new CatalogCourseDto(
            version.CourseId.Value,
            version.Id.Value,
            2,
            "Hygiene",
            24,
            "Hygiene in der Apotheke.",
            Signed);
        dto.ShouldBe(expected);
    }

    [Fact]
    public void A_listed_course_without_a_description_or_thumbnail_carries_neither()
    {
        var dto = Version(null).ToCatalogCourseDto(null);

        dto.Description.ShouldBeNull();
        dto.ThumbnailUrl.ShouldBeNull();
    }

    [Fact]
    public void A_read_version_carries_its_description_and_the_signed_url_given()
    {
        var version = Version("Hygiene in der Apotheke.");

        var dto = version.ToCatalogCourseVersionDto(CatalogCourseVersionStatus.Superseded, Signed);

        dto.Description.ShouldBe("Hygiene in der Apotheke.");
        dto.ThumbnailUrl.ShouldBe(Signed);
        dto.Status.ShouldBe(CatalogCourseVersionStatus.Superseded);
    }

    [Fact]
    public void A_read_version_without_a_description_or_thumbnail_carries_neither()
    {
        var dto = Version(null).ToCatalogCourseVersionDto(CatalogCourseVersionStatus.Current, null);

        dto.Description.ShouldBeNull();
        dto.ThumbnailUrl.ShouldBeNull();
    }

    private static CourseVersion Version(string? description) => CourseVersion.Published(
        CourseVersionIdentifier.From(Guid.CreateVersion7()),
        CourseIdentifier.From(Guid.CreateVersion7()),
        VersionNumber.From(2),
        CourseTitle.From("Hygiene"),
        ValidityMonths.From(24),
        description is null ? null : CourseDescription.From(description),
        []);
}
