using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #728: that Editorial retired a course version, as an aggregate of its own, since it may arrive before the version it
/// retires.
/// </summary>
public class CourseVersionRetirementTests
{
    [Fact]
    public void A_retirement_holds_its_version_and_course()
    {
        var version = CourseVersionIdentifier.From(Guid.CreateVersion7());
        var course = CourseIdentifier.From(Guid.CreateVersion7());

        var retirement = CourseVersionRetirement.Of(
            version,
            course);

        retirement.Id.ShouldBe(version);
        retirement.CourseId.ShouldBe(course);
        retirement.DomainEvents.ShouldBeEmpty();
    }
}
