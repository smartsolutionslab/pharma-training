using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// Editorial, Compliance and Catalog as the assistant's handlers reach them in the evals, without the edge: the search
/// answers the example's own passages whatever the model asked, Compliance answers the records and members of
/// <see cref="AssistantExamples.Pharmacy"/> a page at a time, as the host does, refusing any other pharmacy as a
/// non-member's (<c>module-not-found</c>), and assigns everyone it is given there, and Catalog answers
/// <see cref="AssistantExamples.Courses"/> a page at a time.
/// </summary>
public sealed class AssistantEvalModules(IReadOnlyList<AssistantCoursePassageDto> passages)
    : ICourseContent, IMyAssignments, ITeamCompliance, ICourseCatalog, IPharmacyMembers, ICourseAssignments
{
    public Task<Result<AssistantCourseContentDto>> SearchAsync(
        SearchQuestion question,
        CancellationToken cancellationToken)
    {
        Result<AssistantCourseContentDto> found = new AssistantCourseContentDto(passages);
        return Task.FromResult(found);
    }

    public Task<Result<PagedResult<AssistantOpenCourseDto>>> ListOpenCoursesAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<PagedResult<AssistantOpenCourseDto>> result = AssistantFailures.ModuleNotFound();
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            var courses = AssistantExamples.OpenCourses;
            var pagedResult = new PagedResult<AssistantOpenCourseDto>(
                [.. courses.Skip(page.Skip(pageSize)).Take(pageSize.Value)],
                courses.Count,
                page.Value,
                pageSize.Value);
            result = pagedResult;
        }

        return Task.FromResult(result);
    }

    public Task<Result<AssistantTeamOverdueDto>> ListOverdueCoursesAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<AssistantTeamOverdueDto> result = AssistantFailures.ModuleNotFound();
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            var members = new PagedResult<AssistantOverdueMemberDto>(
                [.. AssistantExamples.OverdueMembers.Skip(page.Skip(pageSize)).Take(pageSize.Value)],
                AssistantExamples.TeamMembers,
                page.Value,
                pageSize.Value);
            var assistantTeamOverdueDto = new AssistantTeamOverdueDto(
                AssistantExamples.TeamOverdueAssignments,
                AssistantExamples.TeamAssignments,
                members);
            result = assistantTeamOverdueDto;
        }

        return Task.FromResult(result);
    }

    public Task<Result<PagedResult<AssistantCourseDto>>> ListCoursesAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var courses = PageOf(AssistantExamples.Courses, page, pageSize);
        Result<PagedResult<AssistantCourseDto>> result = courses;
        return Task.FromResult(result);
    }

    public Task<Result<PagedResult<PharmacyMember>>> ListMembersAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<PagedResult<PharmacyMember>> result = AssistantFailures.ModuleNotFound();
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            result = PageOf(AssistantExamples.Members, page, pageSize);
        }

        return Task.FromResult(result);
    }

    public Task<Result<CourseAssignmentOutcome>> AssignAsync(
        PharmacyIdentifier pharmacy,
        CourseIdentifier course,
        IReadOnlyList<PersonIdentifier> people,
        DueDate dueDate,
        RecurrenceInterval? recurrence,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(people).IsNotNull();

        Result<CourseAssignmentOutcome> result = AssistantFailures.ModuleNotFound();
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            result = new CourseAssignmentOutcome([.. people], []);
        }

        return Task.FromResult(result);
    }

    private static PagedResult<T> PageOf<T>(
        IReadOnlyList<T> items,
        Page page,
        PageSize pageSize) =>
        new([.. items.Skip(page.Skip(pageSize)).Take(pageSize.Value)], items.Count, page.Value, pageSize.Value);
}
