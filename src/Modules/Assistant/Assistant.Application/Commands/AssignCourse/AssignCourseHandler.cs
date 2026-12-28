using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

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
    : ICommandHandler<AssignCourse, Result<AssistantCourseAssignmentDto>>
{
    /// <summary>The most pages of members read, 100 each: Compliance's largest pharmacy fits many times over.</summary>
    private const int MaximumMemberPages = 20;

    /// <summary>The most pages of the catalog read, 100 each.</summary>
    private const int MaximumCoursePages = 10;

    private static PageSize Size { get; } =
        PageSize.TryFrom(PageSize.Maximum, out var size) ? size : PageSize.Default;

    public async Task<Result<AssistantCourseAssignmentDto>> HandleAsync(
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        if (!run.Allows(command.Pharmacy.Value)) return AssistantFailures.NotTheSelectedPharmacy();
        if (!IsValid(command)) return AssistantFailures.InvalidAssignment();

        return await ResolveLearnersAsync(command, cancellationToken) switch
        {
            ApiError error => error,
            List<NamedMember> people => await AssignToAsync(people, command, cancellationToken),
        };
    }

    private static bool IsValid(AssignCourse command)
    {
        if (!command.CourseTitle.CanName) return false;
        if (command.Learners is null) return false;
        if (command.Learners.Count is 0 or > AssignCourse.MaximumLearners) return false;
        if (!command.Learners.All(learner => learner is { CanName: true })) return false;

        var distinct = command.Learners.Distinct(LearnerName.SameName).Count();
        return distinct == command.Learners.Count;
    }

    /// <summary>
    /// Every item of a paged list, 100 a page, until its last page; or, when <paramref name="maximumPages"/> are read
    /// and the list says items are left, a failure, since a match among the items read is then not certain.
    /// </summary>
    private static async Task<Result<List<TItem>>> ReadAsync<TItem>(
        Func<Page, PageSize, Task<Result<PagedResult<TItem>>>> read,
        int maximumPages)
    {
        List<TItem> items = [];
        for (var number = 1; number <= maximumPages; number++)
        {
            if (!Page.TryFrom(number, out var page)) break;

            var answer = await read(page, Size);
            if (answer is ApiError error) return error;
            if (answer is not PagedResult<TItem> found)
            {
                throw new InvalidOperationException("A list answered neither a page nor a refusal.");
            }

            items.AddRange(found.Items);
            if (found.Items.Count == 0 || page.Skip(Size) + found.Items.Count >= found.TotalCount) break;
            if (number == maximumPages) return AssistantFailures.TooManyRecords();
        }

        return items;
    }

    /// <summary>
    /// The person each name the user gave names, with that name as given, in the user's order; or the failure of the
    /// first name that names nobody or several. An erased member has no name, so no name names them.
    /// </summary>
    private static Result<List<NamedMember>> Named(
        IReadOnlyList<LearnerName> learners,
        List<PharmacyMember> listed)
    {
        List<NamedMember> named = [];
        foreach (var member in listed.DistinctBy(member => member.PersonId))
        {
            if (member.Name is not { } memberName) continue;

            named.Add(new NamedMember(member.PersonId, memberName));
        }

        var byName = named.ToLookup(member => member.Name, LearnerName.SameName);
        List<NamedMember> people = [];
        foreach (var name in learners)
        {
            var matches = byName[name].ToList();
            if (matches.Count == 0) return AssistantFailures.LearnerNotFound();
            if (matches.Count > 1) return AssistantFailures.LearnerAmbiguous();

            people.Add(new NamedMember(matches[0].PersonId, name));
        }

        return people;
    }

    /// <summary>The one course listed with the title, or why there is none.</summary>
    private static Result<AssistantCourseDto> Titled(
        CourseTitle title,
        List<AssistantCourseDto> listed)
    {
        var matches = listed
            .DistinctBy(course => course.CourseId)
            .Where(course => title.IsSameTitleAs(course.ToCourseTitle()))
            .ToList();
        if (matches.Count == 0) return AssistantFailures.CourseNotFound();
        if (matches.Count > 1) return AssistantFailures.CourseAmbiguous();

        return matches[0];
    }

    private static Result<AssistantCourseAssignmentDto> Answered(
        CourseAssignmentOutcome outcome,
        AssistantCourseDto course,
        AssignCourse command,
        Dictionary<PersonIdentifier, LearnerName> names)
    {
        // A person Compliance names that the assistant did not send: the contract broke.
        var answered = outcome.Assigned.Concat(outcome.Refused.Select(refused => refused.PersonId));
        if (!answered.All(names.ContainsKey)) return AssistantFailures.ModuleUnavailable();

        return outcome.ToAssistantCourseAssignmentDto(course.Title, command.DueDate, names);
    }

    private async Task<Result<List<NamedMember>>> ResolveLearnersAsync(
        AssignCourse command,
        CancellationToken cancellationToken) =>
        await ReadAsync<PharmacyMember>(
            (page, pageSize) => members.ListMembersAsync(command.Pharmacy, page, pageSize, cancellationToken),
            MaximumMemberPages) switch
        {
            ApiError error => error,
            List<PharmacyMember> listed => Named(command.Learners, listed),
        };

    private async Task<Result<AssistantCourseDto>> ResolveCourseAsync(
        CourseTitle title,
        CancellationToken cancellationToken) =>
        await ReadAsync<AssistantCourseDto>(
            (page, pageSize) => catalog.ListCoursesAsync(page, pageSize, cancellationToken),
            MaximumCoursePages) switch
        {
            ApiError error => error,
            List<AssistantCourseDto> listed => Titled(title, listed),
        };

    /// <summary>Resolves the course and assigns it to the people the names resolved to.</summary>
    private async Task<Result<AssistantCourseAssignmentDto>> AssignToAsync(
        List<NamedMember> people,
        AssignCourse command,
        CancellationToken cancellationToken) =>
        await ResolveCourseAsync(command.CourseTitle, cancellationToken) switch
        {
            ApiError error => error,
            AssistantCourseDto course => await AssignAsync(course, people, command, cancellationToken),
        };

    private async Task<Result<AssistantCourseAssignmentDto>> AssignAsync(
        AssistantCourseDto course,
        List<NamedMember> people,
        AssignCourse command,
        CancellationToken cancellationToken)
    {
        var names = people.ToDictionary(person => person.PersonId, person => person.Name);
        var answer = await assignments.AssignAsync(
            command.Pharmacy,
            course.ToCourseIdentifier(),
            [.. people.Select(person => person.PersonId)],
            command.DueDate,
            command.RecurrenceMonths,
            cancellationToken);
        return answer switch
        {
            ApiError error => error,
            CourseAssignmentOutcome outcome => Answered(outcome, course, command, names),
        };
    }

    /// <summary>A member who has a name: in the member list Compliance's, among the learners the one the user gave.</summary>
    private sealed record NamedMember(
        PersonIdentifier PersonId,
        LearnerName Name);
}
