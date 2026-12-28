using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Queries.ListMyAssignments;

/// <summary>
/// Lists the learner's active assignments in the pharmacy after checking that they are a member there (docs/adr/0003,
/// docs/adr/0015). A learner has a handful of them, so they are resolved, ordered and paged in memory: each state is the
/// assignment's <see cref="AssignmentRecord.StateOn"/> on today's German day, and the version to open follows the running
/// session (docs/adr/0028). The thumbnails of the page's rows are read in one query and a URL is signed only for a row
/// whose course's latest version has one recorded (docs/adr/0051).
/// </summary>
public sealed class ListMyAssignmentsHandler(
    IMemberStore members,
    IAssignmentStore assignments,
    ICourseVersionStore courses,
    ILearnerProgressStore progress,
    IBlobUrls urls,
    TimeProvider time)
    : IQueryHandler<ListMyAssignments, Result<PagedResult<ComplianceMyAssignmentDto>>>
{
    public async Task<Result<PagedResult<ComplianceMyAssignmentDto>>> HandleAsync(
        ListMyAssignments query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var access = await ComplianceAccess.RequireMembershipAsync(
            members,
            query.Learner,
            query.Pharmacy,
            cancellationToken);
        return access switch
        {
            ApiError error => error,
            Unit => await ListAsync(query, cancellationToken),
        };
    }

    private async Task<PagedResult<ComplianceMyAssignmentDto>> ListAsync(
        ListMyAssignments query,
        CancellationToken cancellationToken)
    {
        var today = Timestamp.From(time.GetUtcNow()).DayInGermany();
        var active = await assignments.ReadActiveOfLearnerInPharmacyAsync(
            query.Learner,
            query.Pharmacy,
            cancellationToken);
        List<CourseIdentifier> assigned = [.. active.Select(assignment => assignment.Course).Distinct()];
        var published = (await courses.FindCoursesAsync(
            assigned,
            cancellationToken)).ToDictionary(course => course.Course);
        var running = (await progress.OfLearnerAsync(query.Learner, assigned, cancellationToken))
            .ToDictionary(
                learnerProgress => learnerProgress.Course,
                learnerProgress => learnerProgress.RunningSession());

        List<MyAssignment> rows =
        [
            .. active
                .Select(assignment => Row(assignment, today, published, running))
                .OrderByDescending(row => row.State == AssignmentState.Overdue)
                .ThenBy(row => row.Assignment.DueDate.Value)
                .ThenBy(row => row.Title.Value, StringComparer.InvariantCultureIgnoreCase)
                .ThenBy(row => row.Assignment.Id.Value),
        ];

        List<MyAssignment> page = [.. rows.Skip(query.Page.Skip(query.PageSize)).Take(query.PageSize.Value)];
        var thumbnailUrls = await SignThumbnailsAsync(page, cancellationToken);
        var pagedResult = new PagedResult<ComplianceMyAssignmentDto>(
            [.. page.Select(row => row.ToDto(thumbnailUrls.GetValueOrDefault(row.LatestVersion)))],
            rows.Count,
            query.Page.Value,
            query.PageSize.Value);
        return pagedResult;
    }

    /// <summary>A read URL per latest version on the page whose thumbnail is recorded: a row means the copy is there.</summary>
    private async Task<Dictionary<CourseVersionIdentifier, Uri>> SignThumbnailsAsync(
        List<MyAssignment> page,
        CancellationToken cancellationToken)
    {
        Dictionary<CourseVersionIdentifier, Uri> signed = [];
        if (page.Count == 0) return signed;

        var thumbnails = await courses.FindThumbnailsAsync(
            [.. page.Select(row => row.LatestVersion).Distinct()],
            cancellationToken);
        foreach (var thumbnail in thumbnails)
        {
            var url = await urls.SignReadUrlAsync(thumbnail.Id, thumbnail.Type, cancellationToken);
            signed[thumbnail.Id] = url.Url;
        }

        return signed;
    }

    private static MyAssignment Row(
        AssignmentRecord assignment,
        CalendarDate today,
        Dictionary<CourseIdentifier, PublishedCourse> published,
        Dictionary<CourseIdentifier, LearningSessionStart?> running)
    {
        // An active assignment always has a stored version: assigning refuses a course without one, and the copies are
        // never removed.
        if (!published.TryGetValue(assignment.Course, out var course))
        {
            throw new InvalidOperationException($"Assignment {assignment.Id} is active, but Compliance holds no version of its course {assignment.Course}.");
        }

        var session = running.GetValueOrDefault(assignment.Course);
        return new MyAssignment(
            assignment,
            assignment.StateOn(today),
            course.Title,
            CourseStart.For(session, course),
            course.Latest.Id,
            course.Latest.Description);
    }
}
