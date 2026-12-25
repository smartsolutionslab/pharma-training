using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// #684: a question's run stays in the pharmacy the question names (<c>POST /assistant/answers</c>, #616 D13), as the
/// panel's stays in the pharmacy its state selected. A call to <c>list_my_open_courses</c> or
/// <c>list_team_overdue_courses</c> for another pharmacy, or for any when the question named none or the empty Guid,
/// fails with <c>assistant.not-the-selected-pharmacy</c> before Compliance is asked, and the model answers from that
/// failure. Compliance here answers a page for every pharmacy, so only the run's bound stands in the call's way. The
/// model is <see cref="ToolCallingChatClient"/>, which answers <c>The tool said: </c> and the tool's result; the edge
/// interfaces are substituted.
/// </summary>
public sealed class AskTheAssistantInItsPharmacyTests
{
    private const string MyOpenCourses = "list_my_open_courses";

    private const string TeamOverdueCourses = "list_team_overdue_courses";

    private static readonly Guid Selected = Guid.CreateVersion7();

    private static readonly Guid Other = Guid.CreateVersion7();

    private readonly IMyAssignments myAssignments = Substitute.For<IMyAssignments>();

    private readonly ITeamCompliance teamCompliance = Substitute.For<ITeamCompliance>();

    public AskTheAssistantInItsPharmacyTests()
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
                Arg.Any<Guid>(),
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
                Arg.Any<Guid>(),
                Arg.Any<Page>(),
                Arg.Any<PageSize>(),
                Arg.Any<CancellationToken>())
            .Returns(new Result<AssistantTeamOverdueDto>(assistantTeamOverdueDto));
    }

    /// <summary>
    /// Each read tool, asked by a question that names no pharmacy and called for another, and by one that names the
    /// empty Guid and called for the empty Guid: the empty Guid selects nothing.
    /// </summary>
    public static TheoryData<string, Guid?, Guid> QuestionsWithoutAPharmacy { get; } = new()
    {
        { MyOpenCourses, null, Other },
        { MyOpenCourses, Guid.Empty, Guid.Empty },
        { TeamOverdueCourses, null, Other },
        { TeamOverdueCourses, Guid.Empty, Guid.Empty },
    };

    [Theory]
    [InlineData(MyOpenCourses)]
    [InlineData(TeamOverdueCourses)]
    public async Task A_questions_call_for_another_pharmacy_than_its_own_fails_and_compliance_is_not_asked(string tool)
    {
        var text = await AskAsync(tool, Selected, Other, TestContext.Current.CancellationToken);

        text.ShouldStartWith("The tool said: Failed: assistant.not-the-selected-pharmacy: ");
        AskedFor(tool).ShouldBeEmpty("Compliance is not asked for a pharmacy the question did not name");
    }

    [Theory]
    [MemberData(nameof(QuestionsWithoutAPharmacy))]
    public async Task A_question_without_a_pharmacy_has_its_pharmacy_calls_refused_and_compliance_is_not_asked(
        string tool,
        Guid? questionsPharmacy,
        Guid callsPharmacy)
    {
        var text = await AskAsync(tool, questionsPharmacy, callsPharmacy, TestContext.Current.CancellationToken);

        text.ShouldStartWith(
            "The tool said: Failed: assistant.not-the-selected-pharmacy: ",
            customMessage: "a question that names no pharmacy, or the empty Guid, allows no pharmacy's read");
        AskedFor(tool).ShouldBeEmpty("Compliance is not asked in a run that selected no pharmacy");
    }

    [Theory]
    [InlineData(MyOpenCourses)]
    [InlineData(TeamOverdueCourses)]
    public async Task A_questions_call_for_its_own_pharmacy_returns_compliances_page(string tool)
    {
        var text = await AskAsync(tool, Selected, Selected, TestContext.Current.CancellationToken);

        text.ShouldStartWith("The tool said: {", customMessage: text);
        AskedFor(tool).ShouldBe([Selected]);
    }

    /// <summary>The arguments the model fills for a pharmacy's tool: the pharmacy, and the first page of 10.</summary>
    private static Dictionary<string, object?> PharmacyPage(Guid pharmacy) =>
        new() { ["pharmacy"] = pharmacy.ToString(), ["page"] = 1, ["pageSize"] = 10 };

    /// <summary>The pharmacies Compliance was asked for through the tool's interface, in the order asked.</summary>
    private List<Guid> AskedFor(string tool)
    {
        var calls = tool == MyOpenCourses ? myAssignments.ReceivedCalls() : teamCompliance.ReceivedCalls();
        return [.. calls.Select(call => (Guid)call.GetArguments()[0]!)];
    }

    /// <summary>
    /// One question to the assistant, naming <paramref name="questionsPharmacy"/>, through its query and the dispatcher,
    /// in which the model calls <paramref name="tool"/> for <paramref name="callsPharmacy"/>; the answer's text.
    /// </summary>
    private async Task<string> AskAsync(
        string tool,
        Guid? questionsPharmacy,
        Guid callsPharmacy,
        CancellationToken cancellationToken)
    {
        using var caller = AgentCaller.SignedIn(
            "developer",
            AgentCaller.Sending<ListMyOpenCourses>(),
            AgentCaller.Sending<ListTeamOverdueCourses>());
        var model = new ToolCallingChatClient(tool, PharmacyPage(callsPharmacy));
        await using var services = Services(model);
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            new AskTheAssistant("Welche Kurse sind offen?", questionsPharmacy),
            cancellationToken);

        model.Offered[0].ShouldContain(tool);
        var value = result.ShouldSucceed();
        return value.Text;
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
