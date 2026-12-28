using System.Net;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.TalkToTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Commands;

/// <summary>
/// #662: an agent's assignment stays in the pharmacy the panel selected. In a run of the panel's agent
/// (<see cref="TalkToTheAssistant"/>), a confirmed <c>assign_course</c> whose pharmacy is not the run's selected one, or
/// any when the run selected none, fails with <c>assistant.not-the-selected-pharmacy</c> (409) before Compliance's
/// member list is read, the catalog is asked or anything is assigned. The panel's state is untrusted: it can only narrow
/// what the run may assign, so a state that names no valid pharmacy selects none. Sent outside an agent run (the
/// endpoint), the command assigns in the pharmacy it names, as before. The model is
/// <see cref="ToolCallingChatClient"/>, the approval is replayed as the host rebuilds it, and the host's confirmation is
/// <see cref="ConfirmedToolCalls.Confirm"/> in the caller's request; the edge interfaces are substituted.
/// </summary>
public sealed class AssignCourseInAnAgentRunTests
{
    private const string CallId = "call-1";

    private const string ToolName = "assign_course";

    private static readonly Guid Selected = Guid.CreateVersion7();

    private static readonly Guid Other = Guid.CreateVersion7();

    private static readonly DueDate Due = DueDate.From(new DateOnly(2027, 1, 31));

    private readonly IPharmacyMembers members = Substitute.For<IPharmacyMembers>();

    private readonly ICourseCatalog catalog = Substitute.For<ICourseCatalog>();

    private readonly ICourseAssignments assignments = Substitute.For<ICourseAssignments>();

    private readonly PersonIdentifier person = PersonIdentifier.From(Guid.CreateVersion7());

    private readonly CourseIdentifier course = CourseIdentifier.From(Guid.CreateVersion7());

    public AssignCourseInAnAgentRunTests()
    {
        var anna = new PharmacyMember(person, LearnerName.From("Anna Schmidt"));
        foreach (var pharmacy in new[] { Selected, Other })
        {
            IReadOnlyList<PharmacyMember> pharmacyMembers = [anna];
            var pagedResult = new PagedResult<PharmacyMember>(
                pharmacyMembers,
                1,
                1,
                PageSize.Maximum);
            members.ListMembersAsync(
                PharmacyIdentifier.From(pharmacy),
                Arg.Any<Page>(),
                Arg.Any<PageSize>(),
                Arg.Any<CancellationToken>())
                .Returns(new Result<PagedResult<PharmacyMember>>(pagedResult));
        }

        IReadOnlyList<AssistantCourseDto> assistantCourseDtos = [new AssistantCourseDto(course.Value, "Hygiene")];
        var otherPagedResult = new PagedResult<AssistantCourseDto>(
            assistantCourseDtos,
            1,
            1,
            PageSize.Maximum);
        catalog.ListCoursesAsync(Arg.Any<Page>(), Arg.Any<PageSize>(), Arg.Any<CancellationToken>())
            .Returns(new Result<PagedResult<AssistantCourseDto>>(otherPagedResult));
        Result<CourseAssignmentOutcome> assigned = new CourseAssignmentOutcome([person], []);
        assignments.AssignAsync(
                Arg.Any<PharmacyIdentifier>(),
                Arg.Any<CourseIdentifier>(),
                Arg.Any<IReadOnlyList<PersonIdentifier>>(),
                Arg.Any<DueDate>(),
                Arg.Any<RecurrenceInterval?>(),
                Arg.Any<CancellationToken>())
            .Returns(assigned);
    }

    [Fact]
    public async Task A_confirmed_call_for_another_pharmacy_than_the_selected_one_fails_and_nothing_is_assigned()
    {
        var result = await ConfirmedRunAsync(
            $$"""{ "pharmacyId": "{{Selected}}" }""",
            Other,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("Failed: assistant.not-the-selected-pharmacy: ");
        await NothingWasReadOrAssignedAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{ "pharmacyId": "not a pharmacy" }""")]
    [InlineData("""{ "pharmacyId": "00000000-0000-0000-0000-000000000000" }""")]
    [InlineData("""{ "pharmacyId": 42 }""")]
    [InlineData("[]")]
    public async Task A_confirmed_call_in_a_run_that_selected_no_pharmacy_fails_and_nothing_is_assigned(string? state)
    {
        var result = await ConfirmedRunAsync(state, Other, TestContext.Current.CancellationToken);

        result.ShouldStartWith(
            "Failed: assistant.not-the-selected-pharmacy: ",
            customMessage: "a state naming no valid pharmacy selects none, so it allows no assignment");
        await NothingWasReadOrAssignedAsync();
    }

    [Fact]
    public async Task A_confirmed_call_for_the_selected_pharmacy_assigns_there()
    {
        var result = await ConfirmedRunAsync(
            $$"""{ "pharmacyId": "{{Selected}}" }""",
            Selected,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("{", customMessage: result);
        await assignments.Received(1).AssignAsync(
            PharmacyIdentifier.From(Selected),
            course,
            Arg.Is<IReadOnlyList<PersonIdentifier>>(ids => ids.SequenceEqual(new[] { person })),
            Due,
            null,
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("  ", "Anna Schmidt")]
    [InlineData("Hygiene")]
    [InlineData("Hygiene", "Anna Schmidt", " ")]
    [InlineData("Hygiene", "Anna Schmidt", null)]
    [InlineData("Hygiene", "Anna Schmidt", " anna  SCHMIDT")]
    public async Task A_confirmed_call_that_names_nothing_to_assign_is_answered_as_an_invalid_assignment(
        string courseTitle,
        params string?[] learners)
    {
        var arguments = Arguments(Selected);
        arguments["courseTitle"] = courseTitle;
        arguments["learners"] = learners;

        var result = await ConfirmedRunAsync(
            $$"""{ "pharmacyId": "{{Selected}}" }""",
            arguments,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("Failed: assistant.invalid-assignment: ");
        await NothingWasReadOrAssignedAsync();
    }

    [Fact]
    public async Task The_command_sent_outside_an_agent_run_assigns_in_the_pharmacy_it_names()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = Services(new FakeChatClient("unused"));
        await using var scope = services.CreateAsyncScope();
        var command = new AssignCourse(
            PharmacyIdentifier.From(Other),
            CourseTitle.From("Hygiene"),
            [LearnerName.From("Anna Schmidt")],
            Due,
            null);

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
            command,
            cancellationToken);

        result.ShouldSucceed("the endpoint's caller names the pharmacy in the route");
        await assignments.Received(1).AssignAsync(
            PharmacyIdentifier.From(Other),
            course,
            Arg.Any<IReadOnlyList<PersonIdentifier>>(),
            Due,
            null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_failure_is_a_conflict_with_its_own_code()
    {
        // Pins the status the design gives the code (409) without naming the factory the implementation adds.
        var failures = typeof(AssistantFailures).GetMethods()
            .Where(method => method.ReturnType == typeof(ApiError) && method.GetParameters().Length == 0)
            .Select(method => (ApiError)method.Invoke(null, null)!)
            .Where(error => error.Code == "assistant.not-the-selected-pharmacy")
            .ToList();

        var failure = failures.ShouldHaveSingleItem("AssistantFailures declares assistant.not-the-selected-pharmacy once");
        failure.Status.ShouldBe(HttpStatusCode.Conflict);
    }

    /// <summary><c>assign_course</c>'s arguments as the model passes them, for the given pharmacy.</summary>
    private static Dictionary<string, object?> Arguments(Guid pharmacy) =>
        new()
        {
            ["pharmacy"] = pharmacy.ToString(),
            ["courseTitle"] = "Hygiene",
            ["learners"] = new[] { "Anna Schmidt" },
            ["dueDate"] = "2027-01-31",
            ["recurrenceMonths"] = null,
        };

    private static JsonElement? State(string? json)
    {
        if (json is null) return null;

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// The conversation the host rebuilds for the run that carries the user's approval (#616 D18): the user's message,
    /// the model's call to <c>assign_course</c> as its approval request, and the approval.
    /// </summary>
    private static List<ChatMessage> Approved(Dictionary<string, object?> arguments)
    {
        var request = new ToolApprovalRequestContent(
            "approval-1",
            new FunctionCallContent(CallId, ToolName, arguments));
        return
        [
            new ChatMessage(ChatRole.User, "Weise Anna Schmidt den Kurs Hygiene zu."),
            new ChatMessage(ChatRole.Assistant, [request]),
            new ChatMessage(ChatRole.User, [request.CreateResponse(true)]),
        ];
    }

    /// <summary>
    /// One run of the panel's agent with the given state, carrying an approved call to <c>assign_course</c> for the
    /// given pharmacy that the host confirmed in the caller's request; the tool's result as the model was given it.
    /// </summary>
    private Task<string> ConfirmedRunAsync(
        string? state,
        Guid pharmacy,
        CancellationToken cancellationToken) =>
        ConfirmedRunAsync(state, Arguments(pharmacy), cancellationToken);

    /// <summary>The same with the call's arguments as given.</summary>
    private async Task<string> ConfirmedRunAsync(
        string? state,
        Dictionary<string, object?> arguments,
        CancellationToken cancellationToken)
    {
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<AssignCourse>());
        var model = new ToolCallingChatClient(ToolName, arguments);
        await using var services = Services(model);
        await using var scope = services.CreateAsyncScope();
        var request = new HttpContextAccessor().HttpContext.ShouldNotBeNull();
        ConfirmedToolCalls.Confirm(request, CallId, ToolName, JsonSerializer.SerializeToElement(arguments));

        var run = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            TalkToTheAssistant.Start(Approved(arguments), State(state)),
            cancellationToken);

        var stream = run.ShouldSucceed();
        List<ChatResponseUpdate> updates = [];
        await foreach (var update in stream.WithCancellation(cancellationToken))
        {
            updates.Add(update);
        }

        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().ShouldHaveSingleItem();
        result.CallId.ShouldBe(CallId);
        return result.Result switch
        {
            JsonElement { ValueKind: JsonValueKind.String } text => text.GetString() ?? string.Empty,
            JsonElement json => json.GetRawText(),
            var other => other?.ToString() ?? string.Empty,
        };
    }

    private async Task NothingWasReadOrAssignedAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await members.DidNotReceiveWithAnyArgs().ListMembersAsync(default!, default!, default!, cancellationToken);
        await catalog.DidNotReceiveWithAnyArgs().ListCoursesAsync(default!, default!, cancellationToken);
        await assignments.DidNotReceiveWithAnyArgs().AssignAsync(
            default!,
            default!,
            default!,
            default!,
            default,
            cancellationToken);
    }

    /// <summary>The module's services with what the host provides, and the three edge interfaces substituted.</summary>
    private ServiceProvider Services(IChatClient model)
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        services.AddDispatcher();
        services.AddSingleton(model);
        new AssistantModule().AddServices(services, configuration);
        services.AddSingleton(Substitute.For<ICourseContent>());
        services.AddSingleton(Substitute.For<IMyAssignments>());
        services.AddSingleton(Substitute.For<ITeamCompliance>());
        services.AddSingleton(catalog);
        services.AddSingleton(members);
        services.AddSingleton(assignments);
        return services.BuildServiceProvider();
    }
}
