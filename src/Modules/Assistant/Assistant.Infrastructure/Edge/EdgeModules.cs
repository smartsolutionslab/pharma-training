using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Polly;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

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

    private const string Overdue = "Overdue";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The states the assistant knows, by name; any other means the contract broke, never a guess.</summary>
    private static readonly Dictionary<string, AssistantAssignmentState> States =
        Enum.GetValues<AssistantAssignmentState>().ToDictionary(state => state.ToString(), StringComparer.Ordinal);

    /// <summary>
    /// The states Compliance's matrix names for a cell (its <c>ComplianceAssignmentState</c>), by exact name; any other
    /// means the contract broke, and the assistant never takes it for not overdue.
    /// </summary>
    private static readonly HashSet<string> MatrixStates = new(
        ["Open", "InProgress", "Locked", Overdue, "Completed", "CompletedLate"],
        StringComparer.Ordinal);

    private readonly HttpClient http = http;
    private readonly IHttpContextAccessor accessor = accessor;

    /// <summary>The edge, as service discovery names it.</summary>
    public static Uri Address { get; } = new("http://host");

    public async Task<Result<AssistantCourseContentDto, ApiError>> SearchAsync(
        string question,
        CancellationToken cancellationToken)
    {
        Ensure.That(question).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/editorial/course-content/search?question={Uri.EscapeDataString(question)}&count={PassageCount}");
        var answer = await GetAsync<SearchAnswer>(path, cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        return Success(answer.Value.ToDto());
    }

    public async Task<Result<PagedResult<AssistantOpenCourseDto>, ApiError>> ListOpenCoursesAsync(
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
        var answer = await GetAsync<AssignmentsAnswer>(path, cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        List<AssistantOpenCourseDto> courses = [];
        foreach (var assignment in answer.Value.Items)
        {
            if (!States.TryGetValue(assignment.State, out var state))
            {
                return Failure(AssistantFailures.ModuleUnavailable());
            }

            courses.Add(assignment.ToDto(state));
        }

        return Success(new PagedResult<AssistantOpenCourseDto>(
            courses,
            answer.Value.TotalCount,
            answer.Value.Page,
            answer.Value.PageSize));
    }

    public async Task<Result<AssistantTeamOverdueDto, ApiError>> ListOverdueCoursesAsync(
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
        var answer = await GetAsync<MatrixAnswer>(path, cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        var matrix = answer.Value;
        var titles = new Dictionary<Guid, string>();
        foreach (var course in matrix.Courses)
        {
            titles[course.CourseId] = course.Title;
        }

        // A cell in a state Compliance does not name: the contract broke, before anything is taken for not overdue.
        var cells = matrix.Members.Items.SelectMany(member => member.Cells);
        if (!cells.All(cell => cell.IsKnown)) return Failure(AssistantFailures.ModuleUnavailable());

        List<AssistantOverdueMemberDto> members = [];
        foreach (var member in matrix.Members.Items)
        {
            List<AssistantOverdueCourseDto> overdue = [];
            foreach (var cell in member.Cells.Where(cell => cell.IsOverdue))
            {
                if (!titles.TryGetValue(cell.CourseId, out var title))
                {
                    // A course the matrix has no column for: the contract broke.
                    return Failure(AssistantFailures.ModuleUnavailable());
                }

                overdue.Add(cell.ToDto(title));
            }

            // Only a member with an overdue course is named to the model; the page stays the matrix's.
            if (overdue.Count > 0)
            {
                members.Add(new AssistantOverdueMemberDto(member.Name, overdue));
            }
        }

        return Success(new AssistantTeamOverdueDto(
            matrix.OverdueAssignments,
            matrix.Assignments,
            new PagedResult<AssistantOverdueMemberDto>(
                members,
                matrix.Members.TotalCount,
                matrix.Members.Page,
                matrix.Members.PageSize)));
    }

    public async Task<Result<PagedResult<AssistantCourseDto>, ApiError>> ListCoursesAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/catalog/courses?page={page.Value}&pageSize={pageSize.Value}");
        var answer = await GetAsync<CoursesAnswer>(path, cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        return Success(new PagedResult<AssistantCourseDto>(
            [.. answer.Value.Items.Select(course => course.ToDto())],
            answer.Value.TotalCount,
            answer.Value.Page,
            answer.Value.PageSize));
    }

    public async Task<Result<PagedResult<PharmacyMember>, ApiError>> ListMembersAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        Ensure.That(page).IsNotNull();
        Ensure.That(pageSize).IsNotNull();

        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"/compliance/pharmacies/{pharmacy:D}/members?page={page.Value}&pageSize={pageSize.Value}");
        var answer = await GetAsync<MembersAnswer>(path, cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        return Success(new PagedResult<PharmacyMember>(
            [.. answer.Value.Items.Select(member => member.ToMember())],
            answer.Value.TotalCount,
            answer.Value.Page,
            answer.Value.PageSize));
    }

    public async Task<Result<CourseAssignmentOutcome, ApiError>> AssignAsync(
        Guid pharmacy,
        Guid course,
        IReadOnlyList<Guid> personIds,
        DateOnly dueDate,
        int? recurrenceMonths,
        CancellationToken cancellationToken)
    {
        Ensure.That(personIds).IsNotNull();

        var path = string.Create(CultureInfo.InvariantCulture, $"/compliance/pharmacies/{pharmacy:D}/assignments");
        var request = new AssignRequest(course, personIds, dueDate, recurrenceMonths);
        var answer = await SendAsync<AssignAnswer>(
            token => http.PostAsJsonAsync(new Uri(path, UriKind.Relative), request, Json, token),
            cancellationToken);
        if (answer.IsFailure) return Failure(answer.Error);

        return Success(answer.Value.ToOutcome());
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

    private Task<Result<TAnswer, ApiError>> GetAsync<TAnswer>(
        string path,
        CancellationToken cancellationToken)
        where TAnswer : class, IAnswer =>
        SendAsync<TAnswer>(token => http.GetAsync(new Uri(path, UriKind.Relative), token), cancellationToken);

    /// <summary>Sends a request as the caller and reads the owning module's answer, or the failure it maps to.</summary>
    private async Task<Result<TAnswer, ApiError>> SendAsync<TAnswer>(
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
        where TAnswer : class, IAnswer
    {
        if (!CallerBearer.Of(accessor).HasValue) return Failure(AssistantFailures.NoCaller());

        try
        {
            using var response = await send(cancellationToken);
            if (!response.IsSuccessStatusCode) return Failure(Refusal(response.StatusCode));

            var answer = await response.Content.ReadFromJsonAsync<TAnswer>(Json, cancellationToken);
            // A null answer, or a null element of a list (the serializer lets one through): the contract broke.
            if (answer is null || !answer.IsWhole) return Failure(AssistantFailures.ModuleUnavailable());

            return Success(answer);
        }
        catch (HttpRequestException)
        {
            return Failure(AssistantFailures.ModuleUnavailable());
        }
        catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            return Failure(AssistantFailures.ModuleUnavailable());
        }
        catch (ExecutionRejectedException)
        {
            // The host's resilience pipeline gave up: a timeout (attempt or total) or an open circuit. The caller's own
            // cancellation is an OperationCanceledException, not one of these, and is never caught.
            return Failure(AssistantFailures.ModuleUnavailable());
        }
        catch (JsonException)
        {
            return Failure(AssistantFailures.ModuleUnavailable());
        }
    }

    /// <summary>
    /// An answer of an owning module. The serializer refuses a missing or null property, but not a null element of a
    /// list, so each answer says whether it has none.
    /// </summary>
    private interface IAnswer
    {
        bool IsWhole { get; }
    }

    /// <summary>Editorial's search answer, as far as the assistant reads it.</summary>
    private sealed record SearchAnswer(IReadOnlyList<PassageAnswer> Passages) : IAnswer
    {
        public bool IsWhole => Passages.All(passage => passage is not null);

        public AssistantCourseContentDto ToDto() => new([.. Passages.Select(passage => passage.ToDto())]);
    }

    /// <summary>A passage Editorial found; its course version is not read.</summary>
    private sealed record PassageAnswer(
        Guid CourseId,
        Guid ChapterId,
        string CourseTitle,
        string ChapterTitle,
        string Text)
    {
        public AssistantCoursePassageDto ToDto() => new(
            CourseId,
            ChapterId,
            CourseTitle,
            ChapterTitle,
            Text);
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

    /// <summary>An assignment of the caller; its thumbnail's signed URL and its description are not read.</summary>
    private sealed record AssignmentAnswer(
        Guid CourseId,
        string CourseTitle,
        string State,
        DateOnly DueDate)
    {
        public AssistantOpenCourseDto ToDto(AssistantAssignmentState state) => new(
            CourseId,
            CourseTitle,
            state,
            DueDate);
    }

    /// <summary>Compliance's team matrix, as far as the assistant reads it.</summary>
    private sealed record MatrixAnswer(
        IReadOnlyList<MatrixCourseAnswer> Courses,
        MatrixMembersAnswer Members,
        int Assignments,
        int OverdueAssignments) : IAnswer
    {
        public bool IsWhole =>
            Courses.All(course => course is not null)
            && Members.Items.All(member => member is not null && member.Cells.All(cell => cell is not null));
    }

    /// <summary>A column of the matrix: the course and its title.</summary>
    private sealed record MatrixCourseAnswer(
        Guid CourseId,
        string Title);

    /// <summary>The matrix's page of members.</summary>
    private sealed record MatrixMembersAnswer(
        IReadOnlyList<MatrixMemberAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize);

    /// <summary>A member's row; the member's id is not read.</summary>
    private sealed record MatrixMemberAnswer(
        string Name,
        IReadOnlyList<MatrixCellAnswer> Cells);

    /// <summary>A cell of a member's row: the course, its state and its due date.</summary>
    private sealed record MatrixCellAnswer(
        Guid CourseId,
        string State,
        DateOnly DueDate)
    {
        public bool IsKnown => MatrixStates.Contains(State);

        public bool IsOverdue => string.Equals(State, Overdue, StringComparison.Ordinal);

        public AssistantOverdueCourseDto ToDto(string courseTitle) => new(CourseId, courseTitle, DueDate);
    }

    /// <summary>A page of Catalog's courses.</summary>
    private sealed record CoursesAnswer(
        IReadOnlyList<CourseAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize) : IAnswer
    {
        public bool IsWhole => Items.All(course => course is not null);
    }

    /// <summary>A course of the catalog; its version, description and thumbnail's signed URL are not read.</summary>
    private sealed record CourseAnswer(
        Guid CourseId,
        string Title)
    {
        public AssistantCourseDto ToDto() => new(CourseId, Title);
    }

    /// <summary>A page of a pharmacy's active members from Compliance.</summary>
    private sealed record MembersAnswer(
        IReadOnlyList<MemberAnswer> Items,
        int TotalCount,
        int Page,
        int PageSize) : IAnswer
    {
        public bool IsWhole => Items.All(member => member is not null);
    }

    /// <summary>A member of the pharmacy; the job function is not read.</summary>
    private sealed record MemberAnswer(
        Guid PersonId,
        string Name)
    {
        public PharmacyMember ToMember() => new(PersonId, Name);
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
            Assigned.All(assigned => assigned is not null) && Refused.All(refused => refused is not null);

        public CourseAssignmentOutcome ToOutcome() => new(
            [.. Assigned.Select(assigned => assigned.PersonId)],
            [.. Refused.Select(refused => new RefusedPerson(refused.PersonId, refused.Code))]);
    }

    /// <summary>A person Compliance assigned; the assignment's id is not read.</summary>
    private sealed record AssignedAnswer(Guid PersonId);

    /// <summary>A person Compliance refused, with its code; its message is not passed on.</summary>
    private sealed record RefusedAnswer(
        Guid PersonId,
        string Code);
}
