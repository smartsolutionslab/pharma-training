using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Evals.Tests;

/// <summary>
/// The assistant's use case in the evals: its examples, answered by the module's agent with its tool sent through a
/// dispatcher, and the project's own metrics, scored without a judge from what the tool counted. The model is a
/// stand-in that calls the tool or guesses; the judge is the fake one. No test calls a model.
/// </summary>
public sealed class AssistantEvalTests : IDisposable
{
    private const string UseCaseName = "assistant";

    private const string CountedWithTheTool = "Counted with the tool";
    private const string CountCorrect = "Count correct";

    private readonly DirectoryInfo results = Directory.CreateTempSubdirectory("evals-assistant-");

    [Fact]
    public void The_assistant_is_one_of_the_use_cases_with_examples()
    {
        var assistant = UseCases.All.Where(useCase => useCase.Name == UseCaseName).ShouldHaveSingleItem();

        assistant.Examples.Count.ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task An_answer_that_names_the_tools_count_of_the_text_scores_5_on_both()
    {
        var text = AssistantExamples.Text(AssistantUseCase().Examples[0]);
        using var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = text });

        var scores = await RunFirstExampleAsync(model);

        Score(scores, CountedWithTheTool).ShouldBe(5);
        Score(scores, CountCorrect).ShouldBe(5);
        scores.BelowThreshold(4).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_guessed_count_scores_1_on_both()
    {
        using var model = new FakeChatClient("Der Text hat 999 Wörter.");

        var scores = await RunFirstExampleAsync(model);

        Score(scores, CountedWithTheTool).ShouldBe(1);
        Score(scores, CountCorrect).ShouldBe(1);
    }

    [Fact]
    public async Task Counting_another_text_with_the_tool_scores_1_on_both()
    {
        using var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = "eins zwei" });

        var scores = await RunFirstExampleAsync(model);

        Score(scores, CountedWithTheTool).ShouldBe(1);
        Score(scores, CountCorrect).ShouldBe(1);
    }

    [Fact]
    public async Task Counting_another_text_of_as_many_words_with_the_tool_scores_1_on_both()
    {
        var text = AssistantExamples.Text(AssistantUseCase().Examples[0]);
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var another = string.Join(' ', Enumerable.Repeat("eins", words));
        using var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = another });

        var scores = await RunFirstExampleAsync(model);

        Score(scores, CountedWithTheTool).ShouldBe(1);
        Score(scores, CountCorrect).ShouldBe(1);
    }

    [Fact]
    public async Task Counting_the_text_with_its_spaces_changed_still_counts_the_text()
    {
        var text = AssistantExamples.Text(AssistantUseCase().Examples[0]);
        var respaced = $"  {text.Replace(" ", "\n  ", StringComparison.Ordinal)} ";
        using var model = new ToolCallingChatClient(
            "search_course_content",
            new Dictionary<string, object?> { ["question"] = respaced });

        var scores = await RunFirstExampleAsync(model);

        Score(scores, CountedWithTheTool).ShouldBe(5);
        Score(scores, CountCorrect).ShouldBe(5);
    }

    [Fact]
    public async Task Another_use_cases_answer_gets_no_assistant_metric()
    {
        var review = UseCases.All.Single(useCase => useCase.Name == "ai-content-review");
        using var model = new FakeChatClient("""{"hints":[]}""");
        using var judge = new FakeJudge(5);

        var scores = await EvalRun.RunAsync(
            [new EvalUseCase(review.Name, review.Answer, [review.Examples[0]])],
            model,
            judge,
            results.FullName,
            "assistant-other",
            TestContext.Current.CancellationToken);

        scores.All.ShouldNotContain(score => score.Metric == CountedWithTheTool || score.Metric == CountCorrect);
    }

    public void Dispose() => results.Delete(recursive: true);

    private static EvalUseCase AssistantUseCase() => UseCases.All.Single(useCase => useCase.Name == UseCaseName);

    private static double? Score(
        EvalScores scores,
        string metric) =>
        scores.All.Where(score => score.UseCase == UseCaseName && score.Metric == metric).ShouldHaveSingleItem(metric).Value;

    private async Task<EvalScores> RunFirstExampleAsync(IChatClient model)
    {
        var assistant = AssistantUseCase();
        using var judge = new FakeJudge(5);
        return await EvalRun.RunAsync(
            [new EvalUseCase(assistant.Name, assistant.Answer, [assistant.Examples[0]])],
            model,
            judge,
            results.FullName,
            "assistant",
            TestContext.Current.CancellationToken);
    }
}
