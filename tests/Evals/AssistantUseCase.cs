using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CountWords;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The assistant as the evals run it: the module's agent, given the example's question as the user's message, with its
/// tools sent through <see cref="AssistantEvalDispatcher"/> for the signed-in <see cref="AssistantEvalCaller"/>, as
/// <c>TalkToTheAssistantHandler</c> runs it for the agent panel. The response's text is the agent's answer for the
/// judged metrics; its <see cref="AssistantTranscript"/> is what <see cref="AssistantEvaluator"/> scores.
/// </summary>
public static class AssistantUseCase
{
    public const string Name = "assistant";

    public static async Task<ChatResponse> AnswerAsync(
        IChatClient model,
        EvalExample example,
        CancellationToken cancellationToken)
    {
        Ensure.That(model).IsNotNull();
        Ensure.That(example).IsNotNull();

        var text = AssistantExamples.Text(example);
        var expected = await new CountWordsHandler().HandleAsync(
            new CountWords(text),
            cancellationToken);
        if (expected.IsFailure)
        {
            throw new InvalidOperationException($"The example '{example.Input}' has no words to count: {expected.Error.Code}. Fix the example.");
        }

        using var caller = new AssistantEvalCaller();
        var dispatcher = new AssistantEvalDispatcher();
        var answer = await AssistantAgent.Create(model, dispatcher).RunAsync(
            [new ChatMessage(ChatRole.User, example.Input)],
            cancellationToken: cancellationToken);

        var transcript = new AssistantTranscript(text, expected.Value, [.. dispatcher.Counts]);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer.Text))
        {
            AdditionalProperties = new() { [AssistantTranscript.PropertyName] = transcript.ToJson() },
        };
    }
}
