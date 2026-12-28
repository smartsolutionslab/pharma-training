using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Evals.Tests;

/// <summary>
/// The evals' fake Compliance pages its records as the real one does: a page holds only the records that fall on it,
/// and the total counts them all, so an agent that asks for a later page sees what the host would answer. #616 T23: it
/// is the catalog, the pharmacy's member list and Compliance's assigning too, as <c>assign_course</c> and
/// <c>list_courses</c> reach them: the catalog holds the exact titles the assigning examples need, the pharmacy's members
/// the learners they name.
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

    [Fact]
    public async Task The_catalog_holds_the_exact_titles_the_assigning_examples_name()
    {
        var catalog = modules.ShouldBeAssignableTo<ICourseCatalog>();

        var result = await catalog.ListCoursesAsync(PageOf(1), SizeOf(100), TestContext.Current.CancellationToken);

        var value = result.Value.ShouldBeOfType<PagedResult<AssistantCourseDto>>();
        var titles = value.Items.Select(course => course.Title).ToList();
        titles.ShouldContain("Hygiene");
        titles.ShouldContain("Datenschutz am HV-Tisch");
        titles.ShouldContain("Kühlkette in der Apotheke");
        titles.ShouldBeUnique();
        value.TotalCount.ShouldBe(titles.Count);
    }

    [Fact]
    public async Task The_pharmacys_members_include_every_learner_the_assigning_examples_name()
    {
        var members = modules.ShouldBeAssignableTo<IPharmacyMembers>();

        var result = await members.ListMembersAsync(
            PharmacyIdentifier.From(AssistantExamples.Pharmacy),
            PageOf(1),
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var value = result.Value.ShouldBeOfType<PagedResult<PharmacyMember>>();
        var names = value.Items.Select(member => member.Name?.Value).ToList();
        names.ShouldContain("Lena Lernt");
        names.ShouldContain("Anna Berger");
        names.ShouldContain("Jonas Weber");
        names.ShouldBeUnique();
    }

    [Fact]
    public async Task Another_pharmacys_members_are_refused_as_a_non_members()
    {
        var members = modules.ShouldBeAssignableTo<IPharmacyMembers>();

        var result = await members.ListMembersAsync(
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            PageOf(1),
            SizeOf(100),
            TestContext.Current.CancellationToken);

        var error = result.Value.ShouldBeAssignableTo<ApiError>().ShouldNotBeNull();
        error.Code.ShouldBe("assistant.module-not-found");
    }

    [Fact]
    public async Task Assigning_in_the_pharmacy_assigns_everyone_it_is_given()
    {
        var assignments = modules.ShouldBeAssignableTo<ICourseAssignments>();
        List<PersonIdentifier> people =
        [
            PersonIdentifier.From(Guid.CreateVersion7()),
            PersonIdentifier.From(Guid.CreateVersion7()),
        ];

        var result = await assignments.AssignAsync(
            PharmacyIdentifier.From(AssistantExamples.Pharmacy),
            CourseIdentifier.From(Guid.CreateVersion7()),
            people,
            DueDate.From(new DateOnly(2027, 1, 31)),
            null,
            TestContext.Current.CancellationToken);

        var value = result.Value.ShouldBeOfType<CourseAssignmentOutcome>();
        value.Assigned.ShouldBe(people);
        value.Refused.ShouldBeEmpty();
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

        return result.Value.ShouldBeOfType<PagedResult<AssistantOpenCourseDto>>();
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

        var value = result.Value.ShouldBeOfType<AssistantTeamOverdueDto>();
        return value.Members;
    }
}
