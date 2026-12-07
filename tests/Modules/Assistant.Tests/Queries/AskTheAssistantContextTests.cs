using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// #616 D13 with D12: <c>AskTheAssistant</c> asks the model one user message, the question, with no history; a pharmacy
/// that is a non-empty Guid reaches the model as one <c>&lt;context&gt;</c> user message before it, the same as the
/// panel's, and never in the instructions. No pharmacy, or the empty Guid, adds nothing.
/// </summary>
public class AskTheAssistantContextTests
{
    [Fact]
    public async Task A_pharmacy_puts_one_context_message_before_the_question()
    {
        var pharmacy = Guid.CreateVersion7();
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        await AskAsync(
            services,
            "Welche Kurse muss ich noch abschließen?",
            pharmacy,
            TestContext.Current.CancellationToken);

        var request = model.Requests.ShouldHaveSingleItem();
        var conversation = request.Where(message => message.Role != ChatRole.System).ToList();
        conversation.Count.ShouldBe(2);
        conversation[0].Role.ShouldBe(ChatRole.User);
        conversation[0].Text.ShouldBe($"<context>\nselected-pharmacy: {pharmacy:D}\n</context>");
        conversation[1].Role.ShouldBe(ChatRole.User);
        conversation[1].Text.ShouldBe("Welche Kurse muss ich noch abschließen?");
        var instructions = SystemText(request, model.Options.ShouldHaveSingleItem());
        instructions.ShouldNotContain(pharmacy.ToString("D"), Case.Insensitive);
        instructions.ShouldNotContain("<context>");
    }

    [Fact]
    public async Task No_pharmacy_puts_no_context_message()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        await AskAsync(
            services,
            "Welche Kurse muss ich noch abschließen?",
            null,
            TestContext.Current.CancellationToken);

        var request = model.Requests.ShouldHaveSingleItem();
        request.Where(message => message.Role != ChatRole.System).Select(message => message.Text).ShouldBe(
            ["Welche Kurse muss ich noch abschließen?"]);
        request.ShouldAllBe(message => !message.Text.Contains("<context>"));
    }

    [Fact]
    public async Task The_empty_guid_puts_no_context_message()
    {
        using var model = new FakeChatClient("Gern.");
        await using var services = Services(model);

        await AskAsync(
            services,
            "Welche Kurse muss ich noch abschließen?",
            Guid.Empty,
            TestContext.Current.CancellationToken);

        var request = model.Requests.ShouldHaveSingleItem();
        request.Where(message => message.Role != ChatRole.System).Select(message => message.Text).ShouldBe(
            ["Welche Kurse muss ich noch abschließen?"]);
        request.ShouldAllBe(message => !message.Text.Contains("<context>"));
    }

    /// <summary>What a request told the model as its instructions: the options' instructions and every system message.</summary>
    private static string SystemText(
        IReadOnlyList<ChatMessage> request,
        ChatOptions? options) =>
        string.Join(
            "\n",
            [options?.Instructions ?? string.Empty, .. request.Where(message => message.Role == ChatRole.System).Select(message => message.Text)]);

    /// <summary>The module's services with what the host provides, and stand-ins for what it reads through the edge.</summary>
    private static ServiceProvider Services(IChatClient model)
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
        return services.BuildServiceProvider();
    }

    /// <summary>One question to the assistant, for <paramref name="pharmacy"/>, through its query and the dispatcher.</summary>
    private static async Task<Result<AssistantAnswerDto, ApiError>> AskAsync(
        ServiceProvider services,
        string question,
        Guid? pharmacy,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            new AskTheAssistant(question, pharmacy),
            cancellationToken);
    }
}
