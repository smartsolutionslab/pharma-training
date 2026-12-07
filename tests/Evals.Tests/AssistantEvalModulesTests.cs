using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Evals.Tests;

/// <summary>
/// The evals' fake Compliance pages its records as the real one does: a page holds only the records that fall on it,
/// and the total counts them all, so an agent that asks for a later page sees what the host would answer.
/// </summary>
public sealed class AssistantEvalModulesTests
{
    private readonly AssistantEvalModules modules = new([]);

    [Fact]
    public async Task A_page_after_the_open_courses_holds_none_but_keeps_their_total()
    {
        var courses = await OpenCoursesAsync(2, 20);

        courses.Items.ShouldBeEmpty();
        courses.TotalCount.ShouldBe(AssistantExamples.OpenCourses.Count);
        courses.Page.ShouldBe(2);
        courses.PageSize.ShouldBe(20);
    }

    [Fact]
    public async Task The_second_page_of_one_open_course_holds_exactly_the_second_course()
    {
        var courses = await OpenCoursesAsync(2, 1);

        courses.Items.ShouldHaveSingleItem().ShouldBe(AssistantExamples.OpenCourses[1]);
        courses.TotalCount.ShouldBe(AssistantExamples.OpenCourses.Count);
    }

    [Fact]
    public async Task A_page_after_the_overdue_members_holds_none_but_keeps_the_teams_total()
    {
        var members = await OverdueMembersAsync(2, 20);

        members.Items.ShouldBeEmpty();
        members.TotalCount.ShouldBe(AssistantExamples.TeamMembers);
        members.Page.ShouldBe(2);
        members.PageSize.ShouldBe(20);
    }

    [Fact]
    public async Task The_second_page_of_one_overdue_member_holds_exactly_the_second_member()
    {
        var members = await OverdueMembersAsync(2, 1);

        members.Items.ShouldHaveSingleItem().ShouldBe(AssistantExamples.OverdueMembers[1]);
        members.TotalCount.ShouldBe(AssistantExamples.TeamMembers);
    }

    private static Page PageOf(int value)
    {
        Page.TryFrom(value, out var page).ShouldBeTrue();
        return page.ShouldNotBeNull();
    }

    private static PageSize SizeOf(int value)
    {
        PageSize.TryFrom(value, out var pageSize).ShouldBeTrue();
        return pageSize.ShouldNotBeNull();
    }

    private async Task<PagedResult<AssistantOpenCourseDto>> OpenCoursesAsync(
        int page,
        int pageSize)
    {
        var result = await modules.ListOpenCoursesAsync(
            AssistantExamples.Pharmacy,
            PageOf(page),
            SizeOf(pageSize),
            TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }

    private async Task<PagedResult<AssistantOverdueMemberDto>> OverdueMembersAsync(
        int page,
        int pageSize)
    {
        var result = await modules.ListOverdueCoursesAsync(
            AssistantExamples.Pharmacy,
            PageOf(page),
            SizeOf(pageSize),
            TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        return result.Value.Members;
    }
}
