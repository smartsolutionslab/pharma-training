using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>
/// A request's acting person, marked <see cref="ActingPersonAttribute"/>, comes from the caller's access token over a
/// tool, never from the model or the text it read (#628): the model is not offered it, what it sends for it is replaced,
/// and without a caller to take it from the request is not sent.
/// </summary>
public sealed class ActingPersonTests
{
    [Fact]
    public void The_acting_person_is_not_offered_to_the_model()
    {
        var tool = DispatcherTool.For<WordsReadBy>(Dispatcher(), "Reads words.");

        tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ShouldBe(["text"]);
        tool.JsonSchema.GetProperty("required").EnumerateArray().Select(name => name.GetString()).ShouldBe(["text"]);
    }

    [Fact]
    public async Task The_acting_person_the_model_sends_is_replaced_by_the_callers_subject()
    {
        var subject = Guid.CreateVersion7();
        using var caller = AgentCaller.SignedIn("developer", subject, AgentCaller.Sending<WordsReadBy>());
        var dispatcher = Dispatcher();
        var tool = DispatcherTool.For<WordsReadBy>(dispatcher, "Reads words.");

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "a b", ["readBy"] = Guid.CreateVersion7(), ["ReadBy"] = Guid.CreateVersion7() }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        answer.ShouldNotBeNull().ToString().ShouldBe($"{subject} read a b");
        dispatcher.Requests.OfType<WordsReadBy>().ShouldHaveSingleItem().ReadBy.ShouldBe(Reader.From(subject));
    }

    [Fact]
    public async Task The_acting_person_is_the_callers_subject_when_the_model_sends_none()
    {
        var subject = Guid.CreateVersion7();
        using var caller = AgentCaller.SignedIn("developer", subject, AgentCaller.Sending<WordsReadBy>());
        var dispatcher = Dispatcher();
        var tool = DispatcherTool.For<WordsReadBy>(dispatcher, "Reads words.");

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "a b" }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        answer.ShouldNotBeNull().ToString().ShouldBe($"{subject} read a b");
    }

    [Fact]
    public async Task Without_an_http_caller_a_request_with_an_acting_person_is_refused_and_never_sent()
    {
        var dispatcher = Dispatcher();
        var tool = DispatcherTool.For<WordsReadBy>(dispatcher, "Reads words.");

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "a b", ["readBy"] = Guid.CreateVersion7() }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        answer.ShouldNotBeNull().ToString().ShouldNotBeNull().ShouldStartWith("Refused: ");
        dispatcher.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_refused_a_request_with_an_acting_person_and_it_is_never_sent()
    {
        using var caller = AgentCaller.SignedIn("developer", AgentCaller.Sending<WordsReadBy>());
        var dispatcher = Dispatcher();
        var tool = DispatcherTool.For<WordsReadBy>(dispatcher, "Reads words.");

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "a b", ["readBy"] = Guid.CreateVersion7() }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        answer.ShouldNotBeNull().ToString().ShouldNotBeNull().ShouldStartWith("Refused: ");
        dispatcher.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void An_acting_person_that_is_not_a_value_object_over_a_guid_cannot_become_a_tool()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.For<ReadAsText>(
            Dispatcher(),
            "Reads words."));

        refused.Message.ShouldContain("ReadAsText has the acting person ReadBy");
    }

    [Fact]
    public async Task An_acting_person_held_as_a_guid_is_left_out_of_the_schema_and_bound_from_the_callers_subject()
    {
        var subject = Guid.CreateVersion7();
        using var caller = AgentCaller.SignedIn("developer", subject, AgentCaller.Sending<WordsReadByGuid>());
        var dispatcher = Dispatcher();
        var tool = DispatcherTool.For<WordsReadByGuid>(dispatcher, "Reads words.");

        AIFunctionArguments arguments =
        [
            with(new Dictionary<string, object?> { ["text"] = "a b", ["readBy"] = Guid.CreateVersion7() }),
        ];
        var answer = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ShouldBe(["text"]);
        answer.ShouldNotBeNull().ToString().ShouldBe($"{subject} read a b");
        dispatcher.Requests.OfType<WordsReadByGuid>().ShouldHaveSingleItem().ReadBy.ShouldBe(subject);
    }

    [Fact]
    public void An_acting_person_inside_a_value_the_request_holds_cannot_become_a_tool()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.For<WordsOfAReading>(
            Dispatcher(),
            "Reads words."));

        refused.Message.ShouldContain("WordsOfAReading has the acting person Reading.ReadBy");
    }

    [Fact]
    public void An_acting_person_inside_another_of_the_request_itself_cannot_become_a_tool()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.For<WordsReadEarlier>(
            Dispatcher(),
            "Reads words."));

        refused.Message.ShouldContain("WordsReadEarlier has the acting person Earlier.ReadBy");
    }

    [Fact]
    public void A_command_cannot_become_a_tool()
    {
        var refused = Should.Throw<InvalidOperationException>(() => DispatcherTool.For<RecountWords>(
            Dispatcher(),
            "Recounts words."));

        refused.Message.ShouldContain("RecountWords is a command");
        refused.Message.ShouldContain("docs/adr/0059");
    }

    private static RecordingDispatcher Dispatcher()
    {
        var dispatcher = new Dispatcher(new ServiceCollection()
            .AddScoped<IQueryHandler<WordsReadBy, Result<string, ApiError>>, WordsReadByHandler>()
            .AddScoped<IQueryHandler<WordsReadByGuid, Result<string, ApiError>>, WordsReadByGuidHandler>()
            .BuildServiceProvider()
            .GetRequiredService);

        return new(dispatcher);
    }
}
