using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.TalkToTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// #684: an agent's reads stay in the pharmacy the panel selected, as its assignment does (#662). In a run of the
/// panel's agent (<see cref="TalkToTheAssistant"/>), a call to <c>list_my_open_courses</c> or
/// <c>list_team_overdue_courses</c> whose pharmacy is not the run's selected one, or any when the run selected none,
/// fails with <c>assistant.not-the-selected-pharmacy</c> (409) before Compliance is asked. Compliance here answers a
/// page for every pharmacy, as it would for one the caller belongs to or manages, so only the run's bound stands in the
/// call's way. Sent outside an agent run (the endpoints), the queries read the pharmacy they name, as before. Every tool
/// either agent offers, the panel's or a question's (<see cref="AskTheAssistant"/>), whose arguments name a pharmacy
/// has its refusal tested here, in <c>AskTheAssistantInItsPharmacyTests</c> or in <c>AssignCourseInAnAgentRunTests</c>.
/// The model is <see cref="ToolCallingChatClient"/>; the edge interfaces are substituted.
/// </summary>
public sealed class PharmacyToolsInAnAgentRunTests
{
    private const string MyOpenCourses = "list_my_open_courses";

    private const string TeamOverdueCourses = "list_team_overdue_courses";

    private static readonly Guid Selected = Guid.CreateVersion7();

    private static readonly Guid Other = Guid.CreateVersion7();

    private readonly IMyAssignments myAssignments = Substitute.For<IMyAssignments>();

    private readonly ITeamCompliance teamCompliance = Substitute.For<ITeamCompliance>();

    public PharmacyToolsInAnAgentRunTests()
    {
        AssistantOpenCourseDto open = new(
            Guid.CreateVersion7(),
            "Kühlkette in der Apotheke",
            AssistantAssignmentState.Open,
            new DateOnly(2027, 1, 31));
        Result<PagedResult<AssistantOpenCourseDto>> openCourses = new PagedResult<AssistantOpenCourseDto>(
            [open],
            1,
            1,
            10);
        myAssignments.ListOpenCoursesAsync(
                Arg.Any<PharmacyIdentifier>(),
                Arg.Any<Page>(),
                Arg.Any<PageSize>(),
                Arg.Any<CancellationToken>())
            .Returns(openCourses);
        AssistantOverdueCourseDto overdue = new(Guid.CreateVersion7(), "Hygiene", new DateOnly(2026, 11, 30));
        IReadOnlyList<AssistantOverdueMemberDto> assistantOverdueMemberDtos =
        [
            new AssistantOverdueMemberDto("Anna Berger", [overdue]),
        ];
        var assistantTeamOverdueDto = new AssistantTeamOverdueDto(
            1,
            4,
            new PagedResult<AssistantOverdueMemberDto>(assistantOverdueMemberDtos, 1, 1, 10));
        teamCompliance.ListOverdueCoursesAsync(
                Arg.Any<PharmacyIdentifier>(),
                Arg.Any<Page>(),
                Arg.Any<PageSize>(),
                Arg.Any<CancellationToken>())
            .Returns(new Result<AssistantTeamOverdueDto>(assistantTeamOverdueDto));
    }

    /// <summary>
    /// Each read tool with each panel state that selects no pharmacy, as in <c>AssignCourseInAnAgentRunTests</c>,
    /// called for another pharmacy.
    /// </summary>
    public static TheoryData<string, string?, Guid> RunsWithoutAPharmacy { get; } = new()
    {
        { MyOpenCourses, null, Other },
        { MyOpenCourses, "{}", Other },
        { MyOpenCourses, """{ "pharmacyId": "not a pharmacy" }""", Other },
        { MyOpenCourses, """{ "pharmacyId": "00000000-0000-0000-0000-000000000000" }""", Other },
        { MyOpenCourses, """{ "pharmacyId": 42 }""", Other },
        { MyOpenCourses, "[]", Other },
        { TeamOverdueCourses, null, Other },
        { TeamOverdueCourses, "{}", Other },
        { TeamOverdueCourses, """{ "pharmacyId": "not a pharmacy" }""", Other },
        { TeamOverdueCourses, """{ "pharmacyId": "00000000-0000-0000-0000-000000000000" }""", Other },
        { TeamOverdueCourses, """{ "pharmacyId": 42 }""", Other },
        { TeamOverdueCourses, "[]", Other },
    };

    [Theory]
    [InlineData(MyOpenCourses)]
    [InlineData(TeamOverdueCourses)]
    public async Task A_call_for_another_pharmacy_than_the_selected_one_fails_and_compliance_is_not_asked(string tool)
    {
        var result = await RunAsync(
            tool,
            $$"""{ "pharmacyId": "{{Selected}}" }""",
            Other,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("Failed: assistant.not-the-selected-pharmacy: ");
        AskedFor(tool).ShouldBeEmpty("Compliance is not asked for a pharmacy the run did not select");
    }

    [Theory]
    [MemberData(nameof(RunsWithoutAPharmacy))]
    public async Task A_call_in_a_run_that_selected_no_pharmacy_fails_and_compliance_is_not_asked(
        string tool,
        string? state,
        Guid pharmacy)
    {
        var result = await RunAsync(tool, state, pharmacy, TestContext.Current.CancellationToken);

        result.ShouldStartWith(
            "Failed: assistant.not-the-selected-pharmacy: ",
            customMessage: "a state naming no valid pharmacy selects none, so it allows no pharmacy's read");
        AskedFor(tool).ShouldBeEmpty("Compliance is not asked in a run that selected no pharmacy");
    }

    [Theory]
    [InlineData(MyOpenCourses)]
    [InlineData(TeamOverdueCourses)]
    public async Task A_call_for_the_empty_guid_is_no_valid_call_and_compliance_is_not_asked(string tool)
    {
        var result = await RunAsync(
            tool,
            """{ "pharmacyId": "00000000-0000-0000-0000-000000000000" }""",
            Guid.Empty,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("The arguments are not a ");
        AskedFor(tool).ShouldBeEmpty("Compliance is not asked for a pharmacy that cannot exist");
    }

    [Theory]
    [InlineData(MyOpenCourses)]
    [InlineData(TeamOverdueCourses)]
    public async Task A_call_for_the_selected_pharmacy_returns_compliances_page(string tool)
    {
        var result = await RunAsync(
            tool,
            $$"""{ "pharmacyId": "{{Selected}}" }""",
            Selected,
            TestContext.Current.CancellationToken);

        result.ShouldStartWith("{", customMessage: result);
        AskedFor(tool).ShouldBe([Selected]);
    }

    [Fact]
    public async Task The_queries_sent_outside_an_agent_run_read_the_pharmacy_they_name()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = Services(new FakeChatClient("unused"));
        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

        var pharmacy = PharmacyIdentifier.From(Other);
        var open = await dispatcher.QueryAsync(
            new ListMyOpenCourses(pharmacy, Page.First, PageSize.Default),
            cancellationToken);
        var overdue = await dispatcher.QueryAsync(
            new ListTeamOverdueCourses(pharmacy, Page.First, PageSize.Default),
            cancellationToken);

        open.ShouldSucceed("the endpoint's caller names the pharmacy in the query string");
        overdue.ShouldSucceed("the endpoint's caller names the pharmacy in the route");
        AskedFor(MyOpenCourses).ShouldBe([Other]);
        AskedFor(TeamOverdueCourses).ShouldBe([Other]);
    }

    [Fact]
    public async Task Every_tool_that_takes_a_pharmacy_has_its_run_bound_tested()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);
        await using var scope = services.CreateAsyncScope();
        using var answeringModel = new FakeChatClient("Gern.");
        await using var answeringServices = Services(answeringModel);
        await using var answeringScope = answeringServices.CreateAsyncScope();

        IReadOnlyList<ChatMessage> messages = [new ChatMessage(ChatRole.User, "Was kannst du?")];
        var run = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            TalkToTheAssistant.Start(messages, null),
            cancellationToken);
        var stream = run.ShouldSucceed();
        List<ChatResponseUpdate> updates = [];
        await foreach (var update in stream.WithCancellation(cancellationToken))
        {
            updates.Add(update);
        }

        var answer = await answeringScope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            new AskTheAssistant(AssistantQuestion.From("Was kannst du?"), null),
            cancellationToken);

        updates.ShouldNotBeEmpty();
        answer.ShouldSucceed();
        var tools = model.Options.ShouldHaveSingleItem().ShouldNotBeNull().Tools.ShouldNotBeNull();
        var answeringTools = answeringModel.Options.ShouldHaveSingleItem().ShouldNotBeNull().Tools.ShouldNotBeNull();
        answeringTools.ShouldNotBeEmpty("a question's agent offers the read tools too");
        tools.Concat(answeringTools)
            .OfType<AIFunctionDeclaration>()
            .Where(tool => NamesAPharmacy(tool.JsonSchema))
            .Select(tool => tool.Name)
            .Distinct()
            .ShouldBe(
                [MyOpenCourses, TeamOverdueCourses, "assign_course"],
                ignoreOrder: true,
                customMessage: "a tool whose arguments name a pharmacy (a property whose name contains "
                    + "\"pharmacy\", ignoring case, at any depth of its schema), offered by the panel's agent or a "
                    + "question's, checks AssistantRun.Allows in its handler and has its refusal tested in "
                    + "PharmacyToolsInAnAgentRunTests and AskTheAssistantInItsPharmacyTests (or "
                    + "AssignCourseInAnAgentRunTests); list it here once it does");
    }

    /// <summary>The arguments the model fills for a pharmacy's tool: the pharmacy, and the first page of 10.</summary>
    private static Dictionary<string, object?> PharmacyPage(Guid pharmacy) =>
        new() { ["pharmacy"] = pharmacy.ToString(), ["page"] = 1, ["pageSize"] = 10 };

    private static JsonElement? State(string? json)
    {
        if (json is null) return null;

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>Whether any property of the schema, at any depth, has a name that holds <c>pharmacy</c>.</summary>
    private static bool NamesAPharmacy(JsonElement schema) => schema.ValueKind switch
    {
        JsonValueKind.Object => schema.EnumerateObject().Any(property =>
            property.Name.Contains("pharmacy", StringComparison.OrdinalIgnoreCase) || NamesAPharmacy(property.Value)),
        JsonValueKind.Array => schema.EnumerateArray().Any(NamesAPharmacy),
        _ => false,
    };

    /// <summary>The pharmacies Compliance was asked for through the tool's interface, in the order asked.</summary>
    private List<Guid> AskedFor(string tool)
    {
        var calls = tool == MyOpenCourses ? myAssignments.ReceivedCalls() : teamCompliance.ReceivedCalls();
        return [.. calls.Select(call => ((PharmacyIdentifier)call.GetArguments()[0]!).Value)];
    }

    /// <summary>
    /// One run of the panel's agent with the given state, in which the model calls <paramref name="tool"/> for
    /// <paramref name="pharmacy"/>; the tool's result as the model was given it.
    /// </summary>
    private async Task<string> RunAsync(
        string tool,
        string? state,
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        using var caller = AgentCaller.SignedIn(
            "developer",
            AgentCaller.Sending<ListMyOpenCourses>(),
            AgentCaller.Sending<ListTeamOverdueCourses>());
        var model = new ToolCallingChatClient(tool, PharmacyPage(pharmacy));
        await using var services = Services(model);
        await using var scope = services.CreateAsyncScope();

        IReadOnlyList<ChatMessage> messages = [new ChatMessage(ChatRole.User, "Welche Kurse sind offen?")];
        var run = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            TalkToTheAssistant.Start(messages, State(state)),
            cancellationToken);

        var stream = run.ShouldSucceed();
        List<ChatResponseUpdate> updates = [];
        await foreach (var update in stream.WithCancellation(cancellationToken))
        {
            updates.Add(update);
        }

        model.Offered[0].ShouldContain(tool);
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().ShouldHaveSingleItem();
        return result.Result switch
        {
            JsonElement { ValueKind: JsonValueKind.String } text => text.GetString() ?? string.Empty,
            JsonElement json => json.GetRawText(),
            var other => other?.ToString() ?? string.Empty,
        };
    }

    /// <summary>The module's services with what the host provides, and the edge interfaces substituted.</summary>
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
        services.AddSingleton(myAssignments);
        services.AddSingleton(teamCompliance);
        services.AddSingleton(Substitute.For<ICourseCatalog>());
        services.AddSingleton(Substitute.For<IPharmacyMembers>());
        services.AddSingleton(Substitute.For<ICourseAssignments>());
        return services.BuildServiceProvider();
    }
}
