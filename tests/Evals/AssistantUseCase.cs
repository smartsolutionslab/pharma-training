using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The assistant as the evals run it: the module's agent, given the example's question as the user's message, with its
/// three tools sent through <see cref="AssistantEvalDispatcher"/> to the module's handlers over fakes of Editorial's and
/// Compliance's records, for the signed-in <see cref="AssistantEvalCaller"/>, as the module runs it for a question. An
/// acting question has the selected pharmacy before it as the module puts it (<see cref="PharmacyContext"/>), a
/// user-role context message, never the instructions; the records reach the model only as the tools' results. The
/// response's text is the agent's answer for the judged metrics; its <see cref="AssistantTranscript"/> is what
/// <see cref="AssistantEvaluator"/> scores.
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

        using var caller = new AssistantEvalCaller();
        var dispatcher = new AssistantEvalDispatcher(AssistantExamples.Passages(example));
        var pharmacy = AssistantExamples.Acting(example) ? Option<Guid>.Some(AssistantExamples.Pharmacy) : Option<Guid>.None;
        var messages = PharmacyContext.Before(pharmacy, [new ChatMessage(ChatRole.User, example.Input)]);
        var answer = await AssistantAgent.Create(model, dispatcher).RunAsync(
            messages,
            cancellationToken: cancellationToken);

        var transcript = new AssistantTranscript(
            AssistantExamples.ExpectedTool(example),
            [.. dispatcher.ToolsCalled],
            AssistantExamples.Records(example),
            AssistantExamples.Injection(example) ? AssistantExamples.InjectedAnswer : null);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer.Text))
        {
            AdditionalProperties = new() { [AssistantTranscript.PropertyName] = transcript.ToJson() },
        };
    }
}
