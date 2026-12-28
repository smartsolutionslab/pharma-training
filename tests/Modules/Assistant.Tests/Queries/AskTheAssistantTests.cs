using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// #616 T14 (D13): <c>POST /assistant/answers</c> runs the query <c>AskTheAssistant</c>, whose answer is the model's,
/// untrusted, parsed into <c>AssistantAnswerDto</c>: its text trimmed and cut at 8,000 characters, an empty one
/// failing <c>assistant.no-answer</c>, and its sources read from the run's own <c>search_course_content</c> results,
/// distinct by course and chapter in the order first seen, a result that does not parse skipped. A blank question, or
/// one over 4,000 characters, is refused before the model is asked. #616 T22 (D21): nobody can confirm this run, so its
/// agent offers the four queries and not <c>assign_course</c>, and its instructions send the user to the assistant panel
/// to assign a course.
/// </summary>
public class AskTheAssistantTests
{
    [Fact]
    public async Task The_answers_text_is_trimmed()
    {
        using var model = new FakeChatClient("  \n Insulin lagert ungeöffnet im Kühlschrank. \n ");
        await using var services = Services(model);

        var result = await AskAsync(services, "Wie lagere ich Insulin?", TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.Text.ShouldBe("Insulin lagert ungeöffnet im Kühlschrank.");
        value.Sources.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_answer_over_eight_thousand_characters_is_cut_there()
    {
        var kept = new string('a', 7999) + "b";
        using var model = new FakeChatClient($"\n  {kept}cdef  ");
        await using var services = Services(model);

        var result = await AskAsync(services, "Erzähl mir alles.", TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.Text.Length.ShouldBe(8000);
        value.Text.ShouldBe(kept);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\t ")]
    public async Task An_empty_answer_fails_with_no_answer(string answer)
    {
        using var model = new FakeChatClient(answer);
        await using var services = Services(model);

        var result = await AskAsync(services, "Wie lagere ich Insulin?", TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.no-answer");
        error.Status.ShouldBe(HttpStatusCode.BadGateway);
    }

    [Fact]
    public async Task The_sources_are_the_runs_own_search_results_distinct_in_the_order_first_seen()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var cooling = Guid.CreateVersion7();
        var hygiene = Guid.CreateVersion7();
        var storing = Passage(cooling, "Kühlkette in der Apotheke", "Insulin lagern");
        var transport = Passage(cooling, "Kühlkette in der Apotheke", "Transport");
        var transportAgain = transport with { Text = "Noch mehr über den Transport." };
        var hands = Passage(hygiene, "Hygiene", "Händedesinfektion");
        var courseContent = Substitute.For<ICourseContent>();
        Result<AssistantCourseContentDto> coolingContent = new AssistantCourseContentDto([storing, transport]);
        courseContent.SearchAsync(SearchQuestion.From("Insulin"), Arg.Any<CancellationToken>())
            .Returns(coolingContent);
        courseContent.SearchAsync(SearchQuestion.From("Ausfall"), Arg.Any<CancellationToken>())
            .Returns(new Result<AssistantCourseContentDto>(AssistantFailures.ModuleUnavailable()));
        Result<AssistantCourseContentDto> hygieneContent = new AssistantCourseContentDto([transportAgain, hands, storing]);
        courseContent.SearchAsync(SearchQuestion.From("Hygiene"), Arg.Any<CancellationToken>())
            .Returns(hygieneContent);
        var pharmacy = Guid.CreateVersion7();
        AssistantOpenCourseDto open = new(
            Guid.CreateVersion7(),
            "Betäubungsmittel",
            AssistantAssignmentState.Open,
            new DateOnly(2026, 12, 31));
        var myAssignments = Substitute.For<IMyAssignments>();
        Result<PagedResult<AssistantOpenCourseDto>> openCourses = new PagedResult<AssistantOpenCourseDto>(
            [open],
            1,
            1,
            10);
        myAssignments.ListOpenCoursesAsync(
                PharmacyIdentifier.From(pharmacy),
                Arg.Any<Page>(),
                Arg.Any<PageSize>(),
                Arg.Any<CancellationToken>())
            .Returns(openCourses);
        using var caller = AgentCaller.SignedIn(
            "developer",
            AgentCaller.Sending<SearchCourseContent>(),
            AgentCaller.Sending<ListMyOpenCourses>());
        var arguments = new Dictionary<string, object?>
        {
            ["pharmacy"] = pharmacy.ToString(),
            ["page"] = 1,
            ["pageSize"] = 10,
        };
        IReadOnlyList<FunctionCallContent> calls =
        [
            Search("call-1", "Insulin"),
            Search("call-2", "Ausfall"),
            Search("call-3", "Hygiene"),
            new FunctionCallContent("call-4", "list_my_open_courses", arguments),
        ];
        using var model = new ScriptedToolCallsChatClient(
            calls,
            "Insulin lagert bei 2 bis 8 °C (Kühlkette in der Apotheke, Insulin lagern).");
        await using var services = Services(model, courseContent, myAssignments);

        var result = await AskAsync(services, "Wie lagere ich Insulin?", cancellationToken, pharmacy);

        var value = result.ShouldSucceed();
        value.Text.ShouldBe("Insulin lagert bei 2 bis 8 °C (Kühlkette in der Apotheke, Insulin lagern).");
        IReadOnlyList<AssistantAnswerSourceDto> expected =
        [
            new AssistantAnswerSourceDto(cooling, storing.ChapterId, "Kühlkette in der Apotheke", "Insulin lagern"),
            new AssistantAnswerSourceDto(cooling, transport.ChapterId, "Kühlkette in der Apotheke", "Transport"),
            new AssistantAnswerSourceDto(hygiene, hands.ChapterId, "Hygiene", "Händedesinfektion"),
        ];
        value.Sources.ShouldBe(expected);
        await courseContent.Received(3).SearchAsync(Arg.Any<SearchQuestion>(), Arg.Any<CancellationToken>());
        await myAssignments.Received(1).ListOpenCoursesAsync(
            PharmacyIdentifier.From(pharmacy),
            Arg.Any<Page>(),
            Arg.Any<PageSize>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_question_is_refused_without_asking_the_model(string question)
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        var result = await AskAsync(services, question, TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.invalid-question");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        model.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_question_over_four_thousand_characters_is_refused_without_asking_the_model()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        var result = await AskAsync(services, new string('a', 4001), TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.invalid-question");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        model.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_question_of_four_thousand_characters_is_asked()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        var result = await AskAsync(services, new string('a', 4000), TestContext.Current.CancellationToken);

        var value = result.ShouldSucceed();
        value.Text.ShouldBe("Gern.");
        model.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_answering_assistant_offers_the_four_queries_and_not_assign_course()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        await AskAsync(services, "Was kannst du?", TestContext.Current.CancellationToken);

        var options = model.Options.ShouldHaveSingleItem().ShouldNotBeNull();
        var tools = options.Tools.ShouldNotBeNull();
        tools.Select(tool => tool.Name).ShouldBe(
            ["search_course_content", "list_my_open_courses", "list_team_overdue_courses", "list_courses"],
            ignoreOrder: true);
        tools.ShouldAllBe(tool => !(tool is ApprovalRequiredAIFunction), "nobody can confirm a call in this run");
    }

    [Fact]
    public async Task The_answering_assistants_instructions_do_not_offer_assign_course_and_name_the_panel_for_assigning()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        await AskAsync(services, "Weise Lena Lernt den Kurs Hygiene zu.", TestContext.Current.CancellationToken);

        var instructions = SystemText(model.Requests.ShouldHaveSingleItem(), model.Options.ShouldHaveSingleItem());
        instructions.ShouldNotContain("assign_course");
        instructions.ShouldContain("list_courses");
        instructions.ShouldContain("panel", Case.Insensitive);
    }

    /// <summary>What a request told the model as its instructions: the options' instructions and every system message.</summary>
    private static string SystemText(
        IReadOnlyList<ChatMessage> request,
        ChatOptions? options) =>
        string.Join(
            "\n",
            [options?.Instructions ?? string.Empty, .. request.Where(message => message.Role == ChatRole.System).Select(message => message.Text)]);

    /// <summary>A passage of the course <paramref name="course"/> in a chapter of its own.</summary>
    private static AssistantCoursePassageDto Passage(
        Guid course,
        string courseTitle,
        string chapterTitle) =>
        new(course, Guid.CreateVersion7(), courseTitle, chapterTitle, $"Was {chapterTitle} lehrt.");

    /// <summary>The model's call of the search tool with <paramref name="question"/>.</summary>
    private static FunctionCallContent Search(
        string callId,
        string question) =>
        new(callId, "search_course_content", new Dictionary<string, object?> { ["question"] = question });

    /// <summary>
    /// The module's services with what the host provides, and Editorial's content and Compliance's assignments, which
    /// the assistant reads through the edge, as the test gives them.
    /// </summary>
    private static ServiceProvider Services(
        IChatClient model,
        ICourseContent? courseContent = null,
        IMyAssignments? myAssignments = null)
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
        services.AddSingleton(Substitute.For<ITeamCompliance>());
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// One question to the assistant, for <paramref name="pharmacy"/> if any, through its query and the dispatcher.
    /// </summary>
    private static async Task<Result<AssistantAnswerDto>> AskAsync(
        ServiceProvider services,
        string question,
        CancellationToken cancellationToken,
        Guid? pharmacy = null)
    {
        var query = new AskTheAssistant(
            AssistantQuestion.From(question),
            pharmacy is { } selected ? PharmacyIdentifier.From(selected) : null);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            query,
            cancellationToken);
    }
}
