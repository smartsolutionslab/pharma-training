using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CountWords;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.TalkToTheAssistant;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// The assistant run through its query and the dispatcher, as the host's POST /agents/assistant runs it. #616 T11 (D10,
/// D11, D12): the tool <c>search_course_content</c> is offered, and a signed-in caller gets Editorial's passages back as
/// the tool's own result, the only place retrieved text reaches the model; without a caller the tool is refused before
/// the handler, and Editorial is not asked. #616 T12 (D10, D11): the tools <c>list_my_open_courses</c> and
/// <c>list_team_overdue_courses</c> take the pharmacy the model fills and a page, and a signed-in caller gets
/// Compliance's page back as the tool's result; without a caller each is refused before the handler, and Compliance is
/// not asked.
/// </summary>
public class TalkToTheAssistantTests
{
    [Fact]
    public async Task The_assistant_streams_a_word_count_its_tool_got_through_the_dispatcher()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<CountWords>());
        var model = new ToolCallingChatClient(
            "count_words",
            new Dictionary<string, object?> { ["text"] = "one two three" });
        await using var services = Services(model, Substitute.For<ICourseContent>());

        var updates = await TalkAsync(services, "How many words?", cancellationToken);

        model.Offered[0].ShouldContain("count_words");
        updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result?.ToString().ShouldBe("3");
        string.Concat(updates.Select(update => update.Text)).ShouldBe("The tool said: 3");
    }

    [Fact]
    public async Task Counting_the_words_of_an_empty_text_fails_with_its_code()
    {
        await using var services = Services(new FakeChatClient("unused"), Substitute.For<ICourseContent>());
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            new CountWords(" "),
            TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Error.Code.ShouldBe("assistant.nothing-to-count");
    }

    [Fact]
    public async Task A_signed_in_caller_gets_the_course_passages_as_the_search_tools_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        AssistantCoursePassageDto passage = new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Kühlkette in der Apotheke",
            "Insulin lagern",
            "Insulin lagert ungeöffnet bei 2 bis 8 °C im Kühlschrank.");
        var courseContent = Substitute.For<ICourseContent>();
        courseContent.SearchAsync("Wie lagere ich Insulin?", Arg.Any<CancellationToken>())
            .Returns(Result<AssistantCourseContentDto, ApiError>.Success(new AssistantCourseContentDto([passage])));
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<SearchCourseContent>());
        var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = "Wie lagere ich Insulin?" });
        await using var services = Services(model, courseContent);

        var updates = await TalkAsync(services, "Wie lagere ich Insulin?", cancellationToken);

        model.Offered[0].ShouldContain("search_course_content");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        var found = JsonSerializer.Deserialize<AssistantCourseContentDto>(
            result.ShouldBeOfType<JsonElement>().GetRawText(),
            JsonSerializerOptions.Web);
        found.ShouldNotBeNull().Passages.ShouldBe([passage]);
        await courseContent.Received(1).SearchAsync("Wie lagere ich Insulin?", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_the_search_tool_and_editorial_is_not_asked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courseContent = Substitute.For<ICourseContent>();
        using var caller = AgentCaller.Anonymous(AgentCaller.Sending<SearchCourseContent>());
        var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = "Wie lagere ich Insulin?" });
        await using var services = Services(model, courseContent);

        var updates = await TalkAsync(services, "Wie lagere ich Insulin?", cancellationToken);

        model.Offered[0].ShouldContain("search_course_content");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        result?.ToString().ShouldNotBeNull().ShouldStartWith("Refused: ");
        await courseContent.DidNotReceiveWithAnyArgs().SearchAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_signed_in_caller_gets_their_open_courses_as_the_tools_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = Guid.CreateVersion7();
        AssistantOpenCourseDto course = new(
            Guid.CreateVersion7(),
            "Kühlkette in der Apotheke",
            AssistantAssignmentState.Overdue,
            new DateOnly(2026, 11, 30));
        var myAssignments = Substitute.For<IMyAssignments>();
        myAssignments.ListOpenCoursesAsync(
                pharmacy,
                Arg.Is<Page>(page => page.Value == 1),
                Arg.Is<PageSize>(pageSize => pageSize.Value == 10),
                Arg.Any<CancellationToken>())
            .Returns(Result<PagedResult<AssistantOpenCourseDto>, ApiError>.Success(new([course], 1, 1, 10)));
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<ListMyOpenCourses>());
        var model = new ToolCallingChatClient("list_my_open_courses", PharmacyPage(pharmacy));
        await using var services = Services(model, myAssignments: myAssignments);

        var updates = await TalkAsync(services, "Welche Kurse muss ich noch abschließen?", cancellationToken);

        model.Offered[0].ShouldContain("list_my_open_courses");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        var found = JsonSerializer.Deserialize<PagedResult<AssistantOpenCourseDto>>(
            result.ShouldBeOfType<JsonElement>().GetRawText(),
            JsonSerializerOptions.Web).ShouldNotBeNull();
        found.Items.ShouldBe([course]);
        found.TotalCount.ShouldBe(1);
        found.Page.ShouldBe(1);
        found.PageSize.ShouldBe(10);
        await myAssignments.Received(1).ListOpenCoursesAsync(
            pharmacy,
            Arg.Is<Page>(page => page.Value == 1),
            Arg.Is<PageSize>(pageSize => pageSize.Value == 10),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_their_open_courses_and_compliance_is_not_asked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var myAssignments = Substitute.For<IMyAssignments>();
        using var caller = AgentCaller.Anonymous(AgentCaller.Sending<ListMyOpenCourses>());
        var model = new ToolCallingChatClient("list_my_open_courses", PharmacyPage(Guid.CreateVersion7()));
        await using var services = Services(model, myAssignments: myAssignments);

        var updates = await TalkAsync(services, "Welche Kurse muss ich noch abschließen?", cancellationToken);

        model.Offered[0].ShouldContain("list_my_open_courses");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        result?.ToString().ShouldNotBeNull().ShouldStartWith("Refused: ");
        await myAssignments.DidNotReceiveWithAnyArgs().ListOpenCoursesAsync(
            default,
            default!,
            default!,
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_signed_in_caller_gets_the_teams_overdue_courses_as_the_tools_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = Guid.CreateVersion7();
        AssistantOverdueCourseDto course = new(
            Guid.CreateVersion7(),
            "Kühlkette in der Apotheke",
            new DateOnly(2026, 11, 30));
        AssistantTeamOverdueDto overdue = new(
            1,
            4,
            new PagedResult<AssistantOverdueMemberDto>(
                [new AssistantOverdueMemberDto("Anna Berger", [course])],
                2,
                1,
                10));
        var teamCompliance = Substitute.For<ITeamCompliance>();
        teamCompliance.ListOverdueCoursesAsync(
                pharmacy,
                Arg.Is<Page>(page => page.Value == 1),
                Arg.Is<PageSize>(pageSize => pageSize.Value == 10),
                Arg.Any<CancellationToken>())
            .Returns(Result<AssistantTeamOverdueDto, ApiError>.Success(overdue));
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<ListTeamOverdueCourses>());
        var model = new ToolCallingChatClient("list_team_overdue_courses", PharmacyPage(pharmacy));
        await using var services = Services(model, teamCompliance: teamCompliance);

        var updates = await TalkAsync(services, "Wer im Team ist überfällig?", cancellationToken);

        model.Offered[0].ShouldContain("list_team_overdue_courses");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        var found = JsonSerializer.Deserialize<AssistantTeamOverdueDto>(
            result.ShouldBeOfType<JsonElement>().GetRawText(),
            JsonSerializerOptions.Web).ShouldNotBeNull();
        found.OverdueAssignments.ShouldBe(1);
        found.Assignments.ShouldBe(4);
        found.Members.TotalCount.ShouldBe(2);
        found.Members.Page.ShouldBe(1);
        found.Members.PageSize.ShouldBe(10);
        var member = found.Members.Items.ShouldHaveSingleItem();
        member.Name.ShouldBe("Anna Berger");
        member.Courses.ShouldBe([course]);
        await teamCompliance.Received(1).ListOverdueCoursesAsync(
            pharmacy,
            Arg.Is<Page>(page => page.Value == 1),
            Arg.Is<PageSize>(pageSize => pageSize.Value == 10),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_the_teams_overdue_courses_and_compliance_is_not_asked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var teamCompliance = Substitute.For<ITeamCompliance>();
        using var caller = AgentCaller.Anonymous(AgentCaller.Sending<ListTeamOverdueCourses>());
        var model = new ToolCallingChatClient("list_team_overdue_courses", PharmacyPage(Guid.CreateVersion7()));
        await using var services = Services(model, teamCompliance: teamCompliance);

        var updates = await TalkAsync(services, "Wer im Team ist überfällig?", cancellationToken);

        model.Offered[0].ShouldContain("list_team_overdue_courses");
        var result = updates.SelectMany(update => update.Contents).OfType<FunctionResultContent>().Single().Result;
        result?.ToString().ShouldNotBeNull().ShouldStartWith("Refused: ");
        await teamCompliance.DidNotReceiveWithAnyArgs().ListOverdueCoursesAsync(
            default,
            default!,
            default!,
            TestContext.Current.CancellationToken);
    }

    /// <summary>The arguments the model fills for a pharmacy's tool: the pharmacy, and the first page of 10.</summary>
    private static Dictionary<string, object?> PharmacyPage(Guid pharmacy) =>
        new() { ["pharmacy"] = pharmacy.ToString(), ["page"] = 1, ["pageSize"] = 10 };

    /// <summary>
    /// The module's services with what the host provides, and Editorial's content and Compliance's assignments, which
    /// the assistant reads through the edge, as the test gives them.
    /// </summary>
    private static ServiceProvider Services(
        IChatClient model,
        ICourseContent? courseContent = null,
        IMyAssignments? myAssignments = null,
        ITeamCompliance? teamCompliance = null)
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        services.AddDispatcher();
        services.AddSingleton(model);
        new AssistantModule().AddServices(services, configuration);
        services.AddSingleton(courseContent ?? Substitute.For<ICourseContent>());
        services.AddSingleton(myAssignments ?? Substitute.For<IMyAssignments>());
        services.AddSingleton(teamCompliance ?? Substitute.For<ITeamCompliance>());
        return services.BuildServiceProvider();
    }

    /// <summary>One user message to the assistant, through its query and the dispatcher, and every update it streamed.</summary>
    private static async Task<List<ChatResponseUpdate>> TalkAsync(
        ServiceProvider services,
        string message,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        var result = await dispatcher.QueryAsync(
            TalkToTheAssistant.Start([new ChatMessage(ChatRole.User, message)], null),
            cancellationToken);

        result.IsSuccess.ShouldBeTrue();
        List<ChatResponseUpdate> updates = [];
        await foreach (var update in result.Value.WithCancellation(cancellationToken))
        {
            updates.Add(update);
        }

        return updates;
    }
}
