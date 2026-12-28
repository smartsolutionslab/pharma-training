using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

public class GetCourseVersionTests
{
    [Fact]
    public async Task A_version_is_read_with_its_chapters_in_order_counted_from_one()
    {
        var store = new InMemoryCourseVersionStore();
        var version = DraftWithChapter(out var first);
        var second = ChapterIdentifier.New();
        (version.AddChapter(TextChapter(
            second,
            "Flächendesinfektion",
            "Wischen.")) is ChapterIdentifier).ShouldBeTrue();
        (version.ReorderChapters([second, first]) is Unit).ShouldBeTrue();
        store.Stored.Add(version);

        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());
        var handler = new GetCourseVersionHandler(store, fakeBlobUrls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        var dto = read.ShouldSucceed();
        dto.Id.ShouldBe(version.Id.Value);
        dto.CourseId.ShouldBe(version.Course.Value);
        dto.Number.ShouldBe(1);
        dto.Title.ShouldBe("Hygiene 2027");
        dto.Status.ShouldBe(EditorialCourseVersionStatus.Draft);
        IReadOnlyList<EditorialChapterDto> expected =
        [
            new EditorialChapterDto(
                second.Value,
                1,
                "Flächendesinfektion",
                EditorialChapterKind.Text,
                "Wischen.",
                null,
                null,
                null),
            new EditorialChapterDto(
                first.Value,
                2,
                "Händehygiene",
                EditorialChapterKind.Text,
                "Hände vor und nach …",
                null,
                null,
                null),
        ];
        dto.Chapters.ShouldBe(expected);
    }

    [Fact]
    public async Task A_published_version_is_read_as_published()
    {
        var store = new InMemoryCourseVersionStore();
        var version = Published();
        store.Stored.Add(version);

        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());
        var handler = new GetCourseVersionHandler(store, fakeBlobUrls, NullLogger<GetCourseVersionHandler>.Instance);
        var read = await handler.HandleAsync(
            new GetCourseVersion(version.Id.Value),
            TestContext.Current.CancellationToken);

        read.ShouldSucceed().Status.ShouldBe(EditorialCourseVersionStatus.Published);
    }

    [Fact]
    public async Task An_unknown_id_and_the_empty_guid_are_not_found()
    {
        var fakeBlobUrls = new FakeBlobUrls(new FakeTimeProvider());
        var handler = new GetCourseVersionHandler(
            new InMemoryCourseVersionStore(),
            fakeBlobUrls,
            NullLogger<GetCourseVersionHandler>.Instance);

        var unknown = await handler.HandleAsync(
            new GetCourseVersion(Guid.CreateVersion7()),
            TestContext.Current.CancellationToken);
        var empty = await handler.HandleAsync(new GetCourseVersion(Guid.Empty), TestContext.Current.CancellationToken);

        unknown.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        unknown.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
        empty.ShouldBeRefused().Code.ShouldBe("editorial.course-version-not-found");
        empty.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.NotFound);
    }
}
