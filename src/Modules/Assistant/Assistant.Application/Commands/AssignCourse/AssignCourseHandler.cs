using System.Buffers;
using System.Text;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;

/// <summary>
/// Assigns through Compliance what the user confirmed (#616 D20), in this order, each failure a <c>Result</c> with
/// nothing assigned: it validates the title and the names; resolves each name to exactly one active member through
/// Compliance's member list, which refuses a caller who may not assign courses in the pharmacy; resolves the title to
/// exactly one course of the catalog; and only then assigns. A name or title matches when it is equal after trimming,
/// collapsing inner whitespace, Unicode normalisation (NFC) and case, never in part. The due date and the recurrence are
/// Compliance's to check. The answer names each learner as the user did. Sent by the panel's agent, it first refuses a
/// pharmacy other than the one the panel selected, or any when none is selected (<see cref="AssistantRun"/>, #662).
/// </summary>
public sealed class AssignCourseHandler(
    AssistantRun run,
    IPharmacyMembers members,
    ICourseCatalog catalog,
    ICourseAssignments assignments)
    : ICommandHandler<AssignCourse, Result<AssistantCourseAssignmentDto, ApiError>>
{
    /// <summary>The most pages of members read, 100 each: Compliance's largest pharmacy fits many times over.</summary>
    private const int MaximumMemberPages = 20;

    /// <summary>The most pages of the catalog read, 100 each.</summary>
    private const int MaximumCoursePages = 10;

    private static PageSize Size { get; } =
        PageSize.TryFrom(PageSize.Maximum, out var size) ? size : PageSize.Default;

    public async Task<Result<AssistantCourseAssignmentDto, ApiError>> HandleAsync(
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (!run.Allows(command.Pharmacy)) return Failure(AssistantFailures.NotTheSelectedPharmacy());
        if (!IsValid(command)) return Failure(AssistantFailures.InvalidAssignment());

        var people = await ResolveLearnersAsync(command, cancellationToken);
        if (people.IsFailure) return Failure(people.Error);

        var course = await ResolveCourseAsync(command.CourseTitle, cancellationToken);
        if (course.IsFailure) return Failure(course.Error);

        var names = people.Value.ToDictionary(person => person.PersonId, person => person.Name);
        var outcome = await assignments.AssignAsync(
            command.Pharmacy,
            course.Value.CourseId,
            [.. people.Value.Select(person => person.PersonId)],
            command.DueDate,
            command.RecurrenceMonths,
            cancellationToken);
        if (outcome.IsFailure) return Failure(outcome.Error);

        // A person Compliance names that the assistant did not send: the contract broke.
        var answered = outcome.Value.Assigned.Concat(outcome.Value.Refused.Select(refused => refused.PersonId));
        if (!answered.All(names.ContainsKey)) return Failure(AssistantFailures.ModuleUnavailable());

        return Success(outcome.Value.ToAssistantCourseAssignmentDto(course.Value.Title, command.DueDate, names));
    }

    private static bool IsValid(AssignCourse command)
    {
        if (!IsValidText(command.CourseTitle)) return false;
        if (command.Learners is null) return false;
        if (command.Learners.Count is 0 or > AssignCourse.MaximumLearners) return false;
        if (!command.Learners.All(IsValidText)) return false;

        var distinct = command.Learners.Select(Key).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return distinct == command.Learners.Count;
    }

    private static bool IsValidText(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= AssignCourse.MaximumTextLength;

    /// <summary>
    /// What a name or title is compared by, ignoring case: trimmed, its inner whitespace collapsed to one space and
    /// normalised to NFC. Text that is no valid UTF-16 (a lone surrogate) cannot be normalised and is kept as
    /// collapsed, which no valid text equals.
    /// </summary>
    private static string Key(string text)
    {
        var collapsed = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return IsValidUtf16(collapsed) ? collapsed.Normalize(NormalizationForm.FormC) : collapsed;
    }

    private static bool IsValidUtf16(string text)
    {
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var consumed) != OperationStatus.Done) return false;

            rest = rest[consumed..];
        }

        return true;
    }

    /// <summary>
    /// Every item of a paged list, 100 a page, until its last page; or, when <paramref name="maximumPages"/> are read
    /// and the list says items are left, a failure, since a match among the items read is then not certain.
    /// </summary>
    private static async Task<Result<List<TItem>, ApiError>> ReadAsync<TItem>(
        Func<Page, PageSize, Task<Result<PagedResult<TItem>, ApiError>>> read,
        int maximumPages)
    {
        List<TItem> items = [];
        for (var number = 1; number <= maximumPages; number++)
        {
            if (!Page.TryFrom(number, out var page)) break;

            var answer = await read(page, Size);
            if (answer.IsFailure) return Failure(answer.Error);

            var found = answer.Value;
            items.AddRange(found.Items);
            if (found.Items.Count == 0 || page.Skip(Size) + found.Items.Count >= found.TotalCount) break;
            if (number == maximumPages) return Failure(AssistantFailures.TooManyRecords());
        }

        return Success(items);
    }

    /// <summary>
    /// The person each name the user gave names, with that name as given, in the user's order; or the failure of the
    /// first name that names nobody or several. An erased member has no name, so no name names them.
    /// </summary>
    private async Task<Result<List<NamedMember>, ApiError>> ResolveLearnersAsync(
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        var listed = await ReadAsync<PharmacyMember>(
            (page, pageSize) => members.ListMembersAsync(command.Pharmacy, page, pageSize, cancellationToken),
            MaximumMemberPages);
        if (listed.IsFailure) return Failure(listed.Error);

        List<NamedMember> named = [];
        foreach (var member in listed.Value.DistinctBy(member => member.PersonId))
        {
            if (member.Name is not { } memberName) continue;

            named.Add(new NamedMember(member.PersonId, memberName));
        }

        var byKey = named.ToLookup(member => Key(member.Name), StringComparer.OrdinalIgnoreCase);
        List<NamedMember> people = [];
        foreach (var name in command.Learners)
        {
            var matches = byKey[Key(name)].ToList();
            if (matches.Count == 0) return Failure(AssistantFailures.LearnerNotFound());
            if (matches.Count > 1) return Failure(AssistantFailures.LearnerAmbiguous());

            people.Add(new NamedMember(matches[0].PersonId, name));
        }

        return Success(people);
    }

    /// <summary>The one course of the catalog with the title, or why there is none.</summary>
    private async Task<Result<AssistantCourseDto, ApiError>> ResolveCourseAsync(
        string title,
        CancellationToken cancellationToken)
    {
        var listed = await ReadAsync<AssistantCourseDto>(
            (page, pageSize) => catalog.ListCoursesAsync(page, pageSize, cancellationToken),
            MaximumCoursePages);
        if (listed.IsFailure) return Failure(listed.Error);

        var key = Key(title);
        var matches = listed.Value
            .DistinctBy(course => course.CourseId)
            .Where(course => string.Equals(Key(course.Title), key, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0) return Failure(AssistantFailures.CourseNotFound());
        if (matches.Count > 1) return Failure(AssistantFailures.CourseAmbiguous());

        return Success(matches[0]);
    }

    /// <summary>A member who has a name: in the member list Compliance's, among the learners the one the user gave.</summary>
    private sealed record NamedMember(
        Guid PersonId,
        string Name);
}
