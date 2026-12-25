using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: that Catalog holds its own copy of a course version's thumbnail, as an aggregate of its own, since it may arrive
/// before the version (docs/adr/0051); of a type Editorial accepts, and no other.
/// </summary>
public class CourseVersionThumbnailTests
{
    [Theory]
    [InlineData(ThumbnailType.Png)]
    [InlineData(ThumbnailType.Jpeg)]
    [InlineData(ThumbnailType.Webp)]
    public void A_thumbnail_of_a_type_editorial_accepts_holds_its_version_and_type(ThumbnailType type)
    {
        var version = CourseVersionIdentifier.From(Guid.CreateVersion7());

        var thumbnail = CourseVersionThumbnail.Recorded(
            version,
            type);

        thumbnail.Id.ShouldBe(version);
        thumbnail.Type.ShouldBe(type);
        thumbnail.DomainEvents.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(-1)]
    public void A_thumbnail_of_an_undefined_type_is_refused(int type) =>
        Should.Throw<GuardException>(() => CourseVersionThumbnail.Recorded(
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            (ThumbnailType)type));
}
