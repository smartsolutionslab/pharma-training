using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.Queries;

/// <summary>
/// A search of published course content (#616 D8): a blank or too long question and a count outside 1–8 are refused
/// with their codes before the index is asked; the index's hits come back nearest first as the module's DTOs.
/// </summary>
public class SearchCourseContentTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_question_is_refused_and_nothing_is_searched(string question)
    {
        var index = new StubCourseContentIndex([]);

        var result = await new SearchCourseContentHandler(index).HandleAsync(
            new SearchCourseContent(question, 5),
            TestContext.Current.CancellationToken);

        (result is ApiError).ShouldBeTrue();
        result.ShouldBeRefused().Code.ShouldBe("editorial.invalid-search-question");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.BadRequest);
        index.Searches.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_question_longer_than_the_maximum_is_refused_and_one_at_the_maximum_is_searched()
    {
        var index = new StubCourseContentIndex([]);
        var handler = new SearchCourseContentHandler(index);
        var longest = new string('a', SearchCourseContent.MaximumQuestionLength);

        var refused = await handler.HandleAsync(
            new SearchCourseContent(longest + "a", 5),
            TestContext.Current.CancellationToken);
        var searched = await handler.HandleAsync(
            new SearchCourseContent(longest, 5),
            TestContext.Current.CancellationToken);

        SearchCourseContent.MaximumQuestionLength.ShouldBe(1000);
        (refused is ApiError).ShouldBeTrue();
        refused.ShouldBeRefused().Code.ShouldBe("editorial.invalid-search-question");
        refused.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.BadRequest);
        (searched is EditorialCourseContentSearchDto).ShouldBeTrue();
        index.Searches.ShouldBe([(longest, 5)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(-1)]
    public async Task A_count_outside_one_to_eight_is_refused_and_nothing_is_searched(int count)
    {
        var index = new StubCourseContentIndex([]);

        var result = await new SearchCourseContentHandler(index).HandleAsync(
            new SearchCourseContent("Händehygiene", count),
            TestContext.Current.CancellationToken);

        SearchCourseContent.MaximumCount.ShouldBe(8);
        (result is ApiError).ShouldBeTrue();
        result.ShouldBeRefused().Code.ShouldBe("editorial.invalid-search-count");
        result.ShouldBeRefused().Status.ShouldBe(HttpStatusCode.BadRequest);
        index.Searches.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task A_count_from_one_to_eight_is_searched_as_asked(int count)
    {
        var index = new StubCourseContentIndex([]);

        var result = await new SearchCourseContentHandler(index).HandleAsync(
            new SearchCourseContent("Händehygiene", count),
            TestContext.Current.CancellationToken);

        (result is EditorialCourseContentSearchDto).ShouldBeTrue();
        result.ShouldSucceed().Passages.ShouldBeEmpty();
        index.Searches.ShouldBe([("Händehygiene", count)]);
    }

    [Fact]
    public async Task The_hits_are_mapped_nearest_first_with_their_ids_titles_and_text()
    {
        var nearest = Found("Hygiene", "Händehygiene", "Vor und nach jeder Rezeptur.", 0.1);
        var further = Found("Lagerung", "Kühlkette", "Zwischen 2 und 8 Grad.", 0.4);
        var index = new StubCourseContentIndex([nearest, further]);

        var result = await new SearchCourseContentHandler(index).HandleAsync(
            new SearchCourseContent("Wann desinfizieren?", 5),
            TestContext.Current.CancellationToken);

        (result is EditorialCourseContentSearchDto).ShouldBeTrue();
        result.ShouldSucceed().Passages.Count.ShouldBe(2);
        ShouldDescribe(result.ShouldSucceed().Passages[0], nearest);
        ShouldDescribe(result.ShouldSucceed().Passages[1], further);
    }

    private static FoundCourseContent Found(
        string courseTitle,
        string chapterTitle,
        string text,
        double distance) =>
        new(
            CourseIdentifier.New(),
            CourseVersionIdentifier.New(),
            ChapterIdentifier.New(),
            CourseTitle.From(courseTitle),
            ChapterTitle.From(chapterTitle),
            text,
            distance);

    private static void ShouldDescribe(
        EditorialCourseContentPassageDto passage,
        FoundCourseContent found)
    {
        passage.CourseId.ShouldBe(found.Course.Value);
        passage.CourseVersionId.ShouldBe(found.Version.Value);
        passage.ChapterId.ShouldBe(found.Chapter.Value);
        passage.CourseTitle.ShouldBe(found.CourseTitle.Value);
        passage.ChapterTitle.ShouldBe(found.ChapterTitle.Value);
        passage.Text.ShouldBe(found.Text);
    }
}
