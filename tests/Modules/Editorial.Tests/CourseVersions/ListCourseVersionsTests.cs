using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ListCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

public class ListCourseVersionsTests
{
    [Fact]
    public async Task Versions_are_listed_by_status_with_how_many_there_are()
    {
        var store = new InMemoryCourseVersionStore();
        var draft = Draft("Arbeitsschutz");
        var published = Published("Betäubungsmittel");
        store.Stored.AddRange([draft, published, InReview("Lagerung")]);
        var handler = new ListCourseVersionsHandler(store);

        var drafts = await handler.HandleAsync(
            new ListCourseVersions(CourseVersionStatus.Draft, Page.First, PageSize.Default),
            TestContext.Current.CancellationToken);
        var publishedOnes = await handler.HandleAsync(
            new ListCourseVersions(CourseVersionStatus.Published, Page.First, PageSize.Default),
            TestContext.Current.CancellationToken);

        var expected = new EditorialCourseVersionSummaryDto(
            draft.Id.Value,
            draft.Course.Value,
            1,
            "Arbeitsschutz",
            EditorialCourseVersionStatus.Draft);
        drafts.ShouldSucceed().Items.ShouldHaveSingleItem().ShouldBe(expected);
        drafts.ShouldSucceed().TotalCount.ShouldBe(1);
        var expectedEditorialCourseVersionSummaryDto = new EditorialCourseVersionSummaryDto(
            published.Id.Value,
            published.Course.Value,
            1,
            "Betäubungsmittel",
            EditorialCourseVersionStatus.Published);
        publishedOnes.ShouldSucceed().Items.ShouldHaveSingleItem().ShouldBe(expectedEditorialCourseVersionSummaryDto);
    }

    [Fact]
    public async Task Without_a_status_every_version_is_listed_by_title_then_newest_number_first()
    {
        var store = new InMemoryCourseVersionStore();
        var first = Published("Hygiene 2027");
        var next = first.DraftNext(
            CourseVersionIdentifier.New(),
            Author,
            ChapterIdentifier.New,
            QuestionIdentifier.New,
            AnswerOptionIdentifier.New).ShouldSucceed();
        store.Stored.AddRange([first, Draft("Zytostatika"), next, Draft("Arbeitsschutz")]);

        var listed = await new ListCourseVersionsHandler(store).HandleAsync(
            new ListCourseVersions(null, Page.First, PageSize.Default),
            TestContext.Current.CancellationToken);

        listed.ShouldSucceed().Items.Select(version => (version.Title, version.Number)).ShouldBe(
            [("Arbeitsschutz", 1), ("Hygiene 2027", 2), ("Hygiene 2027", 1), ("Zytostatika", 1)]);
        listed.ShouldSucceed().TotalCount.ShouldBe(4);
    }

    [Fact]
    public async Task Versions_are_listed_a_page_at_a_time()
    {
        var store = new InMemoryCourseVersionStore();
        store.Stored.AddRange([Draft("Cleo"), Draft("Ada"), Draft("Bea")]);

        var page = await new ListCourseVersionsHandler(store).HandleAsync(
            new ListCourseVersions(CourseVersionStatus.Draft, PageOf(2), PageSizeOf(2)),
            TestContext.Current.CancellationToken);

        page.ShouldSucceed().Items.ShouldHaveSingleItem().Title.ShouldBe("Cleo");
        page.ShouldSucceed().TotalCount.ShouldBe(3);
        page.ShouldSucceed().Page.ShouldBe(2);
        page.ShouldSucceed().PageSize.ShouldBe(2);
    }

    [Fact]
    public async Task Without_versions_the_first_page_is_empty()
    {
        var page = await new ListCourseVersionsHandler(new InMemoryCourseVersionStore())
            .HandleAsync(
                new ListCourseVersions(null, Page.First, PageSize.Default),
                TestContext.Current.CancellationToken);

        page.ShouldSucceed().Items.ShouldBeEmpty();
        page.ShouldSucceed().TotalCount.ShouldBe(0);
    }

    private static Page PageOf(int value) =>
        Page.TryFrom(value, out var page) ? page : throw new InvalidOperationException($"{value} is not a page.");

    private static PageSize PageSizeOf(int value) =>
        PageSize.TryFrom(
            value,
            out var pageSize) ? pageSize : throw new InvalidOperationException($"{value} is not a page size.");
}
