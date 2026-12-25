using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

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
    public Task<Result<AssistantCourseContentDto, ApiError>> SearchAsync(
        string question,
        CancellationToken cancellationToken)
    {
        Result<AssistantCourseContentDto, ApiError> found = Success(new AssistantCourseContentDto(passages));
        return Task.FromResult(found);
    }

    public Task<Result<PagedResult<AssistantOpenCourseDto>, ApiError>> ListOpenCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<PagedResult<AssistantOpenCourseDto>, ApiError> result = Failure(AssistantFailures.ModuleNotFound());
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            var courses = AssistantExamples.OpenCourses;
            var pagedResult = new PagedResult<AssistantOpenCourseDto>(
                [.. courses.Skip(page.Skip(pageSize)).Take(pageSize.Value)],
                courses.Count,
                page.Value,
                pageSize.Value);
            result = Success(pagedResult);
        }

        return Task.FromResult(result);
    }

    public Task<Result<AssistantTeamOverdueDto, ApiError>> ListOverdueCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<AssistantTeamOverdueDto, ApiError> result = Failure(AssistantFailures.ModuleNotFound());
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
            result = Success(assistantTeamOverdueDto);
        }

        return Task.FromResult(result);
    }

    public Task<Result<PagedResult<AssistantCourseDto>, ApiError>> ListCoursesAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var courses = PageOf(AssistantExamples.Courses, page, pageSize);
        Result<PagedResult<AssistantCourseDto>, ApiError> result = Success(courses);
        return Task.FromResult(result);
    }

    public Task<Result<PagedResult<PharmacyMember>, ApiError>> ListMembersAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        Result<PagedResult<PharmacyMember>, ApiError> result = Failure(AssistantFailures.ModuleNotFound());
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            result = Success(PageOf(AssistantExamples.Members, page, pageSize));
        }

        return Task.FromResult(result);
    }

    public Task<Result<CourseAssignmentOutcome, ApiError>> AssignAsync(
        Guid pharmacy,
        Guid course,
        IReadOnlyList<Guid> personIds,
        DateOnly dueDate,
        int? recurrenceMonths,
        CancellationToken cancellationToken)
    {
        Ensure.That(personIds).IsNotNull();

        Result<CourseAssignmentOutcome, ApiError> result = Failure(AssistantFailures.ModuleNotFound());
        if (pharmacy == AssistantExamples.Pharmacy)
        {
            result = Success(new CourseAssignmentOutcome([.. personIds], []));
        }

        return Task.FromResult(result);
    }

    private static PagedResult<T> PageOf<T>(
        IReadOnlyList<T> items,
        Page page,
        PageSize pageSize) =>
        new([.. items.Skip(page.Skip(pageSize)).Take(pageSize.Value)], items.Count, page.Value, pageSize.Value);
}
