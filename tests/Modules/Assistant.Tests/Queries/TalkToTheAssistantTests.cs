using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CountWords;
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
/// the handler, and Editorial is not asked.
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

    /// <summary>
    /// The module's services with what the host provides, and Editorial's content, which the assistant reads through the
    /// edge, as the test gives it.
    /// </summary>
    private static ServiceProvider Services(
        IChatClient model,
        ICourseContent courseContent)
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        services.AddDispatcher();
        services.AddSingleton(model);
        new AssistantModule().AddServices(services, configuration);
        services.AddSingleton(courseContent);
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
