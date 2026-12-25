using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>#503: a version is read with its description, or null while it has none.</summary>
public class GetCourseVersionDescriptionTests
{
    [Fact]
    public async Task A_described_version_is_read_with_its_description()
    {
        var store = new InMemoryCourseVersionStore();
        var version = Draft();
        (version.Describe(CourseDescription.From("  Was die Apotheke täglich für saubere Hände tut.\nZweiter Absatz. ")) is Unit).ShouldBeTrue();
        store.Stored.Add(version);

        var read = await Handler(store).HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        read.ShouldSucceed().Description.ShouldBe("Was die Apotheke täglich für saubere Hände tut.\nZweiter Absatz.");
    }

    [Fact]
    public async Task A_version_without_a_description_is_read_with_none()
    {
        var store = new InMemoryCourseVersionStore();
        var version = Draft();
        store.Stored.Add(version);

        var read = await Handler(store).HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        read.ShouldSucceed().Description.ShouldBeNull();
    }

    private static GetCourseVersionHandler Handler(InMemoryCourseVersionStore store)
    {
        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());

        return new(store, fakeBlobUrls, NullLogger<GetCourseVersionHandler>.Instance);
    }
}
