using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Commands;

/// <summary>
/// #616 T21 (D20): <c>AssignCourse</c>, the assistant's confirmed command <c>assign_course</c>, sent through the
/// dispatcher. It validates the course title and the learners' names, resolves each name to exactly one active member
/// through Compliance's member list (<see cref="IPharmacyMembers"/>, 100 a page, at most 20 pages), the title to exactly
/// one course through Catalog (<see cref="ICourseCatalog"/>, 100 a page, at most 10 pages), both by equality after
/// trimming, collapsing inner whitespace, NFC and case, never in part, and only then assigns through Compliance
/// (<see cref="ICourseAssignments"/>). Every failure is a <c>Result</c> with nothing assigned; Compliance's outcome comes
/// back with the names the user gave. The three interfaces cross the module's boundary, so they are substituted.
/// </summary>
public sealed class AssignCourseTests
{
    private static readonly Guid Pharmacy = Guid.CreateVersion7();

    private static readonly DateOnly DueDate = new(2027, 1, 31);

    private readonly IPharmacyMembers members = Substitute.For<IPharmacyMembers>();

    private readonly ICourseCatalog catalog = Substitute.For<ICourseCatalog>();

    private readonly ICourseAssignments assignments = Substitute.For<ICourseAssignments>();

    [Theory]
    [InlineData("a blank course title")]
    [InlineData("a course title over 200 characters")]
    [InlineData("no learners")]
    [InlineData("101 learners")]
    [InlineData("a blank learner")]
    [InlineData("a learner over 200 characters")]
    [InlineData("the same learner twice after normalising")]
    public async Task An_invalid_assignment_is_refused_before_compliance_or_the_catalog_is_asked(string invalid)
    {
        var longName = new string('b', 201);
        var command = invalid switch
        {
            "a blank course title" => Command("   ", ["Anna Schmidt"]),
            "a course title over 200 characters" => Command(new string('a', 201), ["Anna Schmidt"]),
            "no learners" => Command("Hygiene", []),
            "101 learners" => Command("Hygiene", [.. Enumerable.Range(1, 101).Select(index => $"Learner {index}")]),
            "a blank learner" => Command("Hygiene", ["Anna Schmidt", "  "]),
            "a learner over 200 characters" => Command("Hygiene", [longName]),
            _ => Command("Hygiene", ["Anna Schmidt", "  anna   SCHMIDT "]),
        };

        var result = await SendAsync(command);

        var error = result.ShouldBeRefused(invalid);
        error.Code.ShouldBe("assistant.invalid-assignment");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        await members.DidNotReceiveWithAnyArgs().ListMembersAsync(
            default,
            default!,
            default!,
            TestContext.Current.CancellationToken);
        await catalog.DidNotReceiveWithAnyArgs().ListCoursesAsync(
            default!,
            default!,
            TestContext.Current.CancellationToken);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_course_title_and_names_at_their_limits_are_valid_and_compliance_is_asked()
    {
        MembersAre();
        CoursesAre();
        List<string> learners = [new string('b', 200), .. Enumerable.Range(1, 99).Select(index => $"Learner {index}")];

        await SendAsync(Command(new string('a', 200), learners));

        await members.Received().ListMembersAsync(
            Pharmacy,
            Arg.Any<Page>(),
            Arg.Any<PageSize>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Anna Schmidt", "Anna Schmidt")]
    [InlineData("Anna Schmidt", "  Anna Schmidt  ")]
    [InlineData("Anna Schmidt", "Anna   Schmidt")]
    [InlineData("Anna Schmidt", "Anna \t Schmidt")]
    [InlineData("Anna Schmidt", "aNNA sCHMIDT")]
    [InlineData("Lena Müller", "LENA MÜLLER")]
    [InlineData("Lena Müller", "lena müller")]
    public async Task A_name_matches_the_member_after_trimming_whitespace_nfc_and_case(
        string member,
        string given)
    {
        var person = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        MembersAre(new PharmacyMember(person, member), new PharmacyMember(Guid.CreateVersion7(), "Ben Kurz"));
        CoursesAre(new AssistantCourseDto(course, "Hygiene"));
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(Command("Hygiene", [given]));

        result.ShouldSucceed();
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { person })),
            DueDate,
            12,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Anna")]
    [InlineData("Schmidt")]
    [InlineData("Anna Schmid")]
    [InlineData("Anna Schmidt-Berg")]
    [InlineData("Nobody Known")]
    public async Task A_name_no_member_has_in_full_fails_as_learner_not_found_and_nothing_is_assigned(string given)
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));

        var result = await SendAsync(Command("Hygiene", [given]));

        var error = result.ShouldBeRefused("a name matches in full, never in part");
        error.Code.ShouldBe("assistant.learner-not-found");
        error.Status.ShouldBe(HttpStatusCode.NotFound);
        error.Message.ShouldBe(
            AssistantFailures.LearnerNotFound().Message,
            "one fixed message per code (ADR 0027): it never names the name");
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_member_whose_name_was_erased_matches_no_name_and_the_others_are_assigned()
    {
        var anna = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), null), new PharmacyMember(anna, "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(course, "Hygiene"));
        AssignmentAnswers(new CourseAssignmentOutcome([anna], []));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        var value = result.ShouldSucceed("one erased person must not keep the rest of the team from being assigned");
        value.Assigned.ShouldBe(["Anna Schmidt"]);
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { anna })),
            DueDate,
            12,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_name_two_members_share_fails_as_learner_ambiguous_and_nothing_is_assigned()
    {
        MembersAre(
            new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"),
            new PharmacyMember(Guid.CreateVersion7(), "anna  schmidt"));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.learner-ambiguous");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        error.Message.ShouldBe(
            AssistantFailures.LearnerAmbiguous().Message,
            "one fixed message per code (ADR 0027): it never names the name");
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task The_course_title_matches_after_trimming_whitespace_and_case()
    {
        var person = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        MembersAre(new PharmacyMember(person, "Anna Schmidt"));
        CoursesAre(
            new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"),
            new AssistantCourseDto(course, "Hygiene in der Apotheke"));
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(Command("  hygiene IN der   apotheke ", ["Anna Schmidt"]));

        result.ShouldSucceed();
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Any<IReadOnlyList<Guid>>(),
            DueDate,
            12,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Hygiene")]
    [InlineData("Hygiene in der")]
    [InlineData("Kühlkette")]
    public async Task A_course_title_the_catalog_does_not_hold_in_full_fails_as_course_not_found(string given)
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene in der Apotheke"));

        var result = await SendAsync(Command(given, ["Anna Schmidt"]));

        var error = result.ShouldBeRefused("a title matches in full, never in part");
        error.Code.ShouldBe("assistant.course-not-found");
        error.Status.ShouldBe(HttpStatusCode.NotFound);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_course_title_two_courses_share_fails_as_course_ambiguous()
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        CoursesAre(
            new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"),
            new AssistantCourseDto(Guid.CreateVersion7(), "HYGIENE "));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.course-ambiguous");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_refusal_of_the_member_list_fails_as_module_refused_before_the_catalog_or_compliance_assigns()
    {
        members.ListMembersAsync(Pharmacy, Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(new Result<PagedResult<PharmacyMember>>(AssistantFailures.ModuleRefused()));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        var error = result.ShouldBeRefused("Compliance refuses a caller who may not assign courses there");
        error.Code.ShouldBe("assistant.module-refused");
        await catalog.DidNotReceiveWithAnyArgs().ListCoursesAsync(
            default!,
            default!,
            TestContext.Current.CancellationToken);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task The_member_list_is_read_100_a_page_and_never_beyond_20_pages()
    {
        List<PharmacyMember> others = [.. Enumerable.Range(1, 100).Select(index => new PharmacyMember(
            Guid.CreateVersion7(),
            $"Member {index}"))];
        members.ListMembersAsync(Pharmacy, Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(call => new Result<PagedResult<PharmacyMember>>(
                FullPageOf(others, call.Arg<Page>(), call.Arg<PageSize>())));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        result.ShouldBeRefused();
        for (var page = 1; page <= 20; page++)
        {
            var asked = page;
            await members.Received(1).ListMembersAsync(
                Pharmacy,
                Arg.Is<Page>(value => value.Value == asked),
                Arg.Is<PageSize>(size => size.Value == 100),
                Arg.Any<CancellationToken>());
        }

        members.ReceivedCalls().Count().ShouldBe(20, "at most 20 pages of members");
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task The_member_list_is_read_until_its_last_page()
    {
        var person = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        List<PharmacyMember> all =
        [
            .. Enumerable.Range(1, 150).Select(index => new PharmacyMember(Guid.CreateVersion7(), $"Member {index}")),
            new PharmacyMember(person, "Anna Schmidt"),
        ];
        MembersAre([.. all]);
        CoursesAre(new AssistantCourseDto(course, "Hygiene"));
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        result.ShouldSucceed("Anna is on the second page of members");
        members.ReceivedCalls().Count().ShouldBe(2);
    }

    [Fact]
    public async Task The_catalog_is_read_100_a_page_and_never_beyond_10_pages()
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        List<AssistantCourseDto> others = [.. Enumerable.Range(1, 100).Select(index => new AssistantCourseDto(
            Guid.CreateVersion7(),
            $"Course {index}"))];
        catalog.ListCoursesAsync(Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(call => new Result<PagedResult<AssistantCourseDto>>(
                FullPageOf(others, call.Arg<Page>(), call.Arg<PageSize>())));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        result.ShouldBeRefused();
        for (var page = 1; page <= 10; page++)
        {
            var asked = page;
            await catalog.Received(1).ListCoursesAsync(
                Arg.Is<Page>(value => value.Value == asked),
                Arg.Is<PageSize>(size => size.Value == 100),
                Arg.Any<CancellationToken>());
        }

        catalog.ReceivedCalls().Count().ShouldBe(10, "at most 10 pages of courses");
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_member_list_with_members_left_beyond_20_pages_fails_as_too_many_records_though_the_name_matched()
    {
        // Anna is on the first page; a member of the same name may be the 2001st, which is never read.
        List<PharmacyMember> all =
        [
            new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"),
            .. Enumerable.Range(1, 2000).Select(index => new PharmacyMember(Guid.CreateVersion7(), $"Member {index}")),
        ];
        MembersAre([.. all]);
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));
        AssignmentAnswers(new CourseAssignmentOutcome([all[0].PersonId], []));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        members.ReceivedCalls().Count().ShouldBe(20, "20 full pages of 2001 members");
        var error = result.ShouldBeRefused("a match among the members read is unique only when every member was read");
        error.Code.ShouldBe("assistant.too-many-records");
        error.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_catalog_with_courses_left_beyond_10_pages_fails_as_too_many_records_though_the_title_matched()
    {
        // Hygiene is on the first page; a course of the same title may be the 1001st, which is never read.
        var person = Guid.CreateVersion7();
        MembersAre(new PharmacyMember(person, "Anna Schmidt"));
        List<AssistantCourseDto> all =
        [
            new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"),
            .. Enumerable.Range(1, 1000).Select(index => new AssistantCourseDto(
                Guid.CreateVersion7(),
                $"Course {index}")),
        ];
        CoursesAre([.. all]);
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        catalog.ReceivedCalls().Count().ShouldBe(10, "10 full pages of 1001 courses");
        var error = result.ShouldBeRefused("a match among the courses read is unique only when every course was read");
        error.Code.ShouldBe("assistant.too-many-records");
        error.Status.ShouldBe(HttpStatusCode.UnprocessableEntity);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task A_member_list_and_a_catalog_exactly_at_their_page_caps_are_read_whole_and_assign()
    {
        var person = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        PharmacyMember[] all =
        [
            .. Enumerable.Range(1, 1999).Select(index => new PharmacyMember(Guid.CreateVersion7(), $"Member {index}")),
            new PharmacyMember(person, "Anna Schmidt"),
        ];
        MembersAre(all);
        AssistantCourseDto[] assistantCourseDtos =
        [
            .. Enumerable.Range(1, 999).Select(index => new AssistantCourseDto(
                Guid.CreateVersion7(),
                $"Course {index}")),
            new AssistantCourseDto(course, "Hygiene"),
        ];
        CoursesAre(assistantCourseDtos);
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        result.ShouldSucceed("2000 members and 1000 courses are read in full, nothing is left unread");
        members.ReceivedCalls().Count().ShouldBe(20);
        catalog.ReceivedCalls().Count().ShouldBe(10);
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { person })),
            DueDate,
            12,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Compliances_outcome_comes_back_with_the_names_the_user_gave_and_compliances_codes()
    {
        var anna = Guid.CreateVersion7();
        var ben = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        MembersAre(
            new PharmacyMember(anna, "Anna Schmidt"),
            new PharmacyMember(ben, "Ben Kurz"),
            new PharmacyMember(Guid.CreateVersion7(), "Clara Weiss"));
        CoursesAre(new AssistantCourseDto(course, "Hygiene"));
        IReadOnlyList<RefusedPerson> refused = [new RefusedPerson(ben, "compliance.learner-already-assigned")];
        AssignmentAnswers(new CourseAssignmentOutcome([anna], refused));

        var result = await SendAsync(Command("Hygiene", ["anna schmidt", "Ben Kurz"]));

        var outcome = result.ShouldSucceed();
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { anna, ben })),
            DueDate,
            12,
            Arg.Any<CancellationToken>());
        outcome.CourseTitle.ShouldBe("Hygiene");
        outcome.DueDate.ShouldBe(DueDate);
        outcome.Assigned.ShouldBe(["anna schmidt"]);
        IReadOnlyList<AssistantRefusedLearnerDto> expected =
        [
            new AssistantRefusedLearnerDto("Ben Kurz", "compliance.learner-already-assigned"),
        ];
        outcome.Refused.ShouldBe(expected);
    }

    [Fact]
    public async Task A_course_without_recurrence_is_assigned_without_one()
    {
        var person = Guid.CreateVersion7();
        var course = Guid.CreateVersion7();
        MembersAre(new PharmacyMember(person, "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(course, "Hygiene"));
        AssignmentAnswers(new CourseAssignmentOutcome([person], []));

        var result = await SendAsync(new AssignCourse(Pharmacy, "Hygiene", ["Anna Schmidt"], DueDate, null));

        result.ShouldSucceed();
        await assignments.Received(1).AssignAsync(
            Pharmacy,
            course,
            Arg.Any<IReadOnlyList<Guid>>(),
            DueDate,
            null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_failure_of_compliances_assign_call_is_the_commands_failure()
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));
        assignments.AssignAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<Guid>>(),
                Arg.Any<DateOnly>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>())
            .Returns(new Result<CourseAssignmentOutcome>(AssistantFailures.ModuleRejected()));

        var result = await SendAsync(Command("Hygiene", ["Anna Schmidt"]));

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-rejected");
    }

    [Fact]
    public async Task A_member_list_that_answers_nothing_throws_and_nothing_is_assigned()
    {
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));

        await Should.ThrowAsync<InvalidOperationException>(() => SendAsync(Command("Hygiene", ["Anna Schmidt"])));

        await members.ReceivedWithAnyArgs(1).ListMembersAsync(
            default,
            default!,
            default!,
            TestContext.Current.CancellationToken);
        await NothingWasAssignedAsync();
    }

    [Fact]
    public async Task An_assignment_that_answers_nothing_throws_and_is_never_reported_as_done()
    {
        MembersAre(new PharmacyMember(Guid.CreateVersion7(), "Anna Schmidt"));
        CoursesAre(new AssistantCourseDto(Guid.CreateVersion7(), "Hygiene"));

        await Should.ThrowAsync<InvalidOperationException>(() => SendAsync(Command("Hygiene", ["Anna Schmidt"])));
    }

    private static AssignCourse Command(
        string courseTitle,
        IReadOnlyList<string> learners) =>
        new(Pharmacy, courseTitle, learners, DueDate, 12);

    /// <summary>A page of the given items, as an owning module pages them.</summary>
    private static PagedResult<T> PageOf<T>(
        IReadOnlyList<T> all,
        Page page,
        PageSize pageSize) =>
        new([.. all.Skip(page.Skip(pageSize)).Take(pageSize.Value)], all.Count, page.Value, pageSize.Value);

    /// <summary>The same full page of a list that says it has 100,000 items, whichever page is asked for.</summary>
    private static PagedResult<T> FullPageOf<T>(
        IReadOnlyList<T> items,
        Page page,
        PageSize pageSize) =>
        new(items, 100_000, page.Value, pageSize.Value);

    /// <summary>The pharmacy's active members, as Compliance's member list pages them.</summary>
    private void MembersAre(params PharmacyMember[] all) =>
        members.ListMembersAsync(Pharmacy, Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(call => new Result<PagedResult<PharmacyMember>>(
                PageOf(all, call.Arg<Page>(), call.Arg<PageSize>())));

    /// <summary>The catalog's courses, as Catalog pages them.</summary>
    private void CoursesAre(params AssistantCourseDto[] all) =>
        catalog.ListCoursesAsync(Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(call => new Result<PagedResult<AssistantCourseDto>>(
                PageOf(all, call.Arg<Page>(), call.Arg<PageSize>())));

    private void AssignmentAnswers(CourseAssignmentOutcome outcome) =>
        assignments.AssignAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<Guid>>(),
                Arg.Any<DateOnly>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>())
            .Returns(new Result<CourseAssignmentOutcome>(outcome));

    private async Task NothingWasAssignedAsync() =>
        await assignments.DidNotReceiveWithAnyArgs().AssignAsync(
            default,
            default,
            default!,
            default,
            default,
            TestContext.Current.CancellationToken);

    /// <summary>The command through the module's dispatcher, with the three edge interfaces substituted.</summary>
    private async Task<Result<AssistantCourseAssignmentDto>> SendAsync(AssignCourse command)
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        services.AddDispatcher();
        services.AddSingleton<IChatClient>(new FakeChatClient("unused"));
        new AssistantModule().AddServices(services, configuration);
        services.AddSingleton(members);
        services.AddSingleton(catalog);
        services.AddSingleton(assignments);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
            command,
            TestContext.Current.CancellationToken);
    }
}
