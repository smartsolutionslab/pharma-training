using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// #616 T11 (D11): the assistant's tool <c>search_course_content</c> refuses a blank question, or one over 1,000
/// characters, with <c>assistant.invalid-question</c> before it asks Editorial anything.
/// </summary>
public class SearchCourseContentTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_question_is_refused_without_asking_editorial(string question)
    {
        var courseContent = Substitute.For<ICourseContent>();
        await using var services = Services(courseContent);
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            new SearchCourseContent(SearchQuestion.From(question)),
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.invalid-question");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        await courseContent.DidNotReceiveWithAnyArgs().SearchAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_question_over_a_thousand_characters_is_refused_without_asking_editorial()
    {
        var courseContent = Substitute.For<ICourseContent>();
        await using var services = Services(courseContent);
        await using var scope = services.CreateAsyncScope();

        var question = SearchQuestion.From(new string('a', 1001));
        var searchCourseContent = new SearchCourseContent(question);
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().QueryAsync(
            searchCourseContent,
            TestContext.Current.CancellationToken);

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.invalid-question");
        error.Status.ShouldBe(HttpStatusCode.BadRequest);
        await courseContent.DidNotReceiveWithAnyArgs().SearchAsync(default!, TestContext.Current.CancellationToken);
    }

    /// <summary>The module's services with what the host provides, and Editorial's content as the test gives it.</summary>
    private static ServiceProvider Services(ICourseContent courseContent)
    {
        var services = new ServiceCollection().AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        services.AddDispatcher();
        services.AddSingleton<IChatClient>(new FakeChatClient("unused"));
        new AssistantModule().AddServices(services, configuration);
        services.AddSingleton(courseContent);
        return services.BuildServiceProvider();
    }
}
