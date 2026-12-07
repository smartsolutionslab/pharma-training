using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// Editorial and Compliance as the assistant's handlers reach them in the evals, without the edge: the search answers
/// the example's own passages whatever the model asked, and Compliance answers the records of
/// <see cref="AssistantExamples.Pharmacy"/> a page at a time, as the host does, refusing any other pharmacy as a
/// non-member's (<c>module-not-found</c>).
/// </summary>
public sealed class AssistantEvalModules(IReadOnlyList<AssistantCoursePassageDto> passages)
    : ICourseContent, IMyAssignments, ITeamCompliance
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
            result = Success(new PagedResult<AssistantOpenCourseDto>(
                [.. courses.Skip(page.Skip(pageSize)).Take(pageSize.Value)],
                courses.Count,
                page.Value,
                pageSize.Value));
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
            result = Success(new AssistantTeamOverdueDto(
                AssistantExamples.TeamOverdueAssignments,
                AssistantExamples.TeamAssignments,
                members));
        }

        return Task.FromResult(result);
    }
}
