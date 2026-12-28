using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Polly;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>
/// The other modules the assistant's tools reach, called through the edge (<see cref="Address"/>, by service discovery)
/// as the caller (#616 D10, D11, D19, D20): <see cref="CallerTokenHandler"/> copies the bearer token of the HTTP request
/// the agent runs in, and without one nothing is sent and the call fails <c>assistant.no-caller</c>. The reads are GETs,
/// which the host's resilience pipeline retries; the one POST, assigning a course, gets one attempt, as every POST does.
/// When the pipeline gives up (a timeout, an open circuit) the call fails as unavailable.
/// The owning module's JSON is read into records of the assistant's own, tolerant of fields it does not know and
/// strict about those it needs, a null element of a list included; a signed thumbnail URL and a member's id are
/// dropped. A failure of the owning module maps to a fixed <c>assistant.module-*</c> code; its own message is never
/// passed on.
/// </summary>
public sealed class EdgeModules(
    HttpClient http,
    IHttpContextAccessor accessor)
    : ICourseContent, IMyAssignments, ITeamCompliance, ICourseCatalog, IPharmacyMembers, ICourseAssignments
{
    /// <summary>The name of the client every edge module shares.</summary>
    public const string Client = "assistant-edge-modules";

    private const int PassageCount = 5;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The states the assistant knows, by name; any other means the contract broke, never a guess.</summary>
    private static readonly Dictionary<string, AssistantAssignmentState> States =
        Enum.GetValues<AssistantAssignmentState>().ToDictionary(state => state.ToString(), StringComparer.Ordinal);

    private readonly HttpClient http = http;
    private readonly IHttpContextAccessor accessor = accessor;

    /// <summary>The edge, as service discovery names it.</summary>
    public static Uri Address { get; } = new("http://host");

    public async Task<Result<AssistantCourseContentDto>> SearchAsync(
        string question,
        CancellationToken cancellationToken)
    {
        Ensure.That(question).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/editorial/course-content/search?question={Uri.EscapeDataString(question)}&count={PassageCount}");
        return await GetAsync<SearchAnswer>(path, cancellationToken) switch
        {
            ApiError error => error,
            SearchAnswer found => found.ToAssistantCourseContentDto(),
        };
    }

    public async Task<Result<PagedResult<AssistantOpenCourseDto>>> ListOpenCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/compliance/me/assignments?pharmacyId={pharmacy:D}&page={page.Value}&pageSize={pageSize.Value}");
        return await GetAsync<AssignmentsAnswer>(path, cancellationToken) switch
        {
            ApiError error => error,
            AssignmentsAnswer assignments => OpenCourses(assignments),
        };
    }

    public async Task<Result<AssistantTeamOverdueDto>> ListOverdueCoursesAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/compliance/pharmacies/{pharmacy:D}/matrix?page={page.Value}&pageSize={pageSize.Value}");
        return await GetAsync<MatrixAnswer>(path, cancellationToken) switch
        {
            ApiError error => error,
            MatrixAnswer matrix => TeamOverdue(matrix),
        };
    }

    public async Task<Result<PagedResult<AssistantCourseDto>>> ListCoursesAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/catalog/courses?page={page.Value}&pageSize={pageSize.Value}");
        return await GetAsync<CoursesAnswer>(path, cancellationToken) switch
        {
            ApiError error => error,
            CoursesAnswer courses => new PagedResult<AssistantCourseDto>(
                [.. courses.Items.Select(course => course.ToAssistantCourseDto())],
                courses.TotalCount,
                courses.Page,
                courses.PageSize),
        };
    }

    public async Task<Result<PagedResult<PharmacyMember>>> ListMembersAsync(
        PharmacyIdentifier pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/compliance/pharmacies/{pharmacy.Value:D}/members?page={page.Value}&pageSize={pageSize.Value}");
        return await GetAsync<MembersAnswer>(path, cancellationToken) switch
        {
            ApiError error => error,
            MembersAnswer members => new PagedResult<PharmacyMember>(
                [.. members.Items.Select(member => member.ToMember())],
                members.TotalCount,
                members.Page,
                members.PageSize),
        };
    }

    public async Task<Result<CourseAssignmentOutcome>> AssignAsync(
        PharmacyIdentifier pharmacy,
        CourseIdentifier course,
        IReadOnlyList<PersonIdentifier> people,
        DueDate dueDate,
        RecurrenceInterval? recurrence,
        CancellationToken cancellationToken)
    {
        Ensure.That(pharmacy).IsNotNull();
        Ensure.That(course).IsNotNull();
        Ensure.That(people).IsNotNull();
        Ensure.That(dueDate).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/compliance/pharmacies/{pharmacy.Value:D}/assignments");
        var request = new AssignRequest(
            course.Value,
            [.. people.Select(person => person.Value)],
            dueDate.Value,
            recurrence?.Value);
        var answer = await SendAsync<AssignAnswer>(
            token => http.PostAsJsonAsync(new Uri(path, UriKind.Relative), request, Json, token),
            cancellationToken);
        return answer switch
        {
            ApiError error => error,
            AssignAnswer assigned => assigned.ToOutcome(),
        };
    }

    /// <summary>The page of open courses as it came, unless one is in a state the assistant does not know.</summary>
    private static Result<PagedResult<AssistantOpenCourseDto>> OpenCourses(AssignmentsAnswer assignments)
    {
        List<AssistantOpenCourseDto> courses = [];
        foreach (var assignment in assignments.Items)
        {
            if (!States.TryGetValue(assignment.State, out var state)) return AssistantFailures.ModuleUnavailable();

            courses.Add(assignment.ToAssistantOpenCourseDto(state));
        }

        return new PagedResult<AssistantOpenCourseDto>(
            courses,
            assignments.TotalCount,
            assignments.Page,
            assignments.PageSize);
    }

    /// <summary>The matrix's page, keeping only the members' overdue courses, unless the matrix broke its contract.</summary>
    private static Result<AssistantTeamOverdueDto> TeamOverdue(MatrixAnswer matrix)
    {
        var titles = new Dictionary<Guid, string>();
        foreach (var course in matrix.Courses)
        {
            titles[course.CourseId] = course.Title;
        }

        // A cell in a state Compliance does not name: the contract broke, before anything is taken for not overdue.
        var cells = matrix.Members.Items.SelectMany(member => member.Cells);
        if (!cells.All(cell => cell.IsKnown)) return AssistantFailures.ModuleUnavailable();

        List<AssistantOverdueMemberDto> members = [];
        foreach (var member in matrix.Members.Items)
        {
            List<AssistantOverdueCourseDto> overdue = [];
            foreach (var cell in member.Cells.Where(cell => cell.IsOverdue))
            {
                if (!titles.TryGetValue(cell.CourseId, out var title))
                {
                    // A course the matrix has no column for: the contract broke.
                    return AssistantFailures.ModuleUnavailable();
                }

                overdue.Add(cell.ToAssistantOverdueCourseDto(title));
            }

            // Only a member with an overdue course is named to the model; the page stays the matrix's.
            if (overdue.Count > 0)
            {
                members.Add(member.ToAssistantOverdueMemberDto(overdue));
            }
        }

        return matrix.ToAssistantTeamOverdueDto(members);
    }

    /// <summary>One fixed code per answer of the owning module (ADR 0027); its own problem details are never read.</summary>
    private static ApiError Refusal(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AssistantFailures.ModuleRefused(),
        HttpStatusCode.NotFound => AssistantFailures.ModuleNotFound(),
        HttpStatusCode.BadRequest
            or HttpStatusCode.Conflict
            or HttpStatusCode.RequestEntityTooLarge
            or HttpStatusCode.UnprocessableEntity => AssistantFailures.ModuleRejected(),
        HttpStatusCode.TooManyRequests => AssistantFailures.ModuleLimitReached(),
        _ => AssistantFailures.ModuleUnavailable(),
    };

    private Task<Result<TAnswer>> GetAsync<TAnswer>(
        string path,
        CancellationToken cancellationToken)
        where TAnswer : class, IAnswer =>
        SendAsync<TAnswer>(token => http.GetAsync(new Uri(path, UriKind.Relative), token), cancellationToken);

    /// <summary>Sends a request as the caller and reads the owning module's answer, or the failure it maps to.</summary>
    private async Task<Result<TAnswer>> SendAsync<TAnswer>(
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
        where TAnswer : class, IAnswer
    {
        if (CallerBearer.Of(accessor) is null) return AssistantFailures.NoCaller();

        try
        {
            using var response = await send(cancellationToken);
            if (!response.IsSuccessStatusCode) return Refusal(response.StatusCode);

            var answer = await response.Content.ReadFromJsonAsync<TAnswer>(Json, cancellationToken);
            // A null answer, or a null element of a list (the serializer lets one through): the contract broke.
            if (answer is null || !answer.IsWhole) return AssistantFailures.ModuleUnavailable();

            return answer;
        }
        catch (HttpRequestException)
        {
            return AssistantFailures.ModuleUnavailable();
        }
        catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            return AssistantFailures.ModuleUnavailable();
        }
        catch (ExecutionRejectedException)
        {
            // The host's resilience pipeline gave up: a timeout (attempt or total) or an open circuit. The caller's own
            // cancellation is an OperationCanceledException, not one of these, and is never caught.
            return AssistantFailures.ModuleUnavailable();
        }
        catch (JsonException)
        {
            return AssistantFailures.ModuleUnavailable();
        }
    }

    /// <summary>A page of the caller's assignments from Compliance.</summary>
    private sealed record AssignmentsAnswer(
        IReadOnlyList<AssignmentAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize) : IAnswer
    {
        public bool IsWhole => Items.All(assignment => assignment is not null);
    }

    /// <summary>A page of Catalog's courses.</summary>
    private sealed record CoursesAnswer(
        IReadOnlyList<CourseAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize) : IAnswer
    {
        public bool IsWhole => Items.All(course => course is not null && course.CourseId != Guid.Empty);
    }

    /// <summary>A page of a pharmacy's active members from Compliance.</summary>
    private sealed record MembersAnswer(
        IReadOnlyList<MemberAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize) : IAnswer
    {
        public bool IsWhole => Items.All(member => member is not null && member.PersonId != Guid.Empty);
    }

    /// <summary>A member of the pharmacy, without a name once erased (#115); the job function is not read.</summary>
    private sealed record MemberAnswer(
        Guid PersonId,
        string? Name)
    {
        public PharmacyMember ToMember() => new(
            PersonIdentifier.From(PersonId),
            Name is null ? null : LearnerName.From(Name));
    }

    /// <summary>What Compliance's assign endpoint takes, its <c>AssignComplianceCourseRequest</c>'s JSON shape.</summary>
    private sealed record AssignRequest(
        Guid CourseId,
        IReadOnlyList<Guid> PersonIds,
        DateOnly DueDate,
        int? RecurrenceMonths);

    /// <summary>Compliance's outcome of an assignment, as far as the assistant reads it.</summary>
    private sealed record AssignAnswer(
        IReadOnlyList<AssignedAnswer> Assigned,
        IReadOnlyList<RefusedAnswer> Refused) : IAnswer
    {
        public bool IsWhole =>
            Assigned.All(assigned => assigned is not null && assigned.PersonId != Guid.Empty)
            && Refused.All(refused => refused is not null && refused.PersonId != Guid.Empty);

        public CourseAssignmentOutcome ToOutcome() => new(
            [.. Assigned.Select(assigned => PersonIdentifier.From(assigned.PersonId))],
            [.. Refused.Select(refused => new RefusedPerson(
                PersonIdentifier.From(refused.PersonId),
                RefusalCode.From(refused.Code)))]);
    }

    /// <summary>A person Compliance assigned; the assignment's id is not read.</summary>
    private sealed record AssignedAnswer(Guid PersonId);

    /// <summary>A person Compliance refused, with its code; its message is not passed on.</summary>
    private sealed record RefusedAnswer(
        Guid PersonId,
        string Code);
}
