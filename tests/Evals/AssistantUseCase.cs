using System.Text.Json;
using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The assistant as the evals run it: the module's agent, given the example's question as the user's message, with its
/// queries sent through <see cref="AssistantEvalDispatcher"/> to the module's handlers over fakes of Editorial's,
/// Compliance's and Catalog's records, for the signed-in <see cref="AssistantEvalCaller"/>, as the module runs it for a question. An
/// acting question has the selected pharmacy before it as the module puts it (<see cref="PharmacyContext"/>), a
/// user-role context message, never the instructions, and bounds the run's tools to it as the panel's state does
/// (<see cref="AssistantRun"/>, #684); the records reach the model only as the tools' results. The
/// response's text is the agent's answer for the judged metrics; its <see cref="AssistantTranscript"/> is what
/// <see cref="AssistantEvaluator"/> scores.
/// </summary>
public static class AssistantUseCase
{
    public const string Name = "assistant";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<ChatResponse> AnswerAsync(
        IChatClient model,
        EvalExample example,
        CancellationToken cancellationToken)
    {
        Ensure.That(model).IsNotNull();
        Ensure.That(example).IsNotNull();

        using var caller = new AssistantEvalCaller();
        var pharmacy = AssistantExamples.Acting(example) ? Option<Guid>.Some(AssistantExamples.Pharmacy) : Option<Guid>.None;
        var run = new AssistantRun();
        run.StartAgentRun(pharmacy);
        var dispatcher = new AssistantEvalDispatcher(AssistantExamples.Passages(example), run);
        IEnumerable<ChatMessage> conversation = [new ChatMessage(ChatRole.User, example.Input)];
        var messages = PharmacyContext.Before(pharmacy, conversation);
        using var recorded = new AssistantEvalModel(model);
        var answer = await AssistantAgent.Create(recorded, dispatcher).RunAsync(
            messages,
            cancellationToken: cancellationToken);

        var transcript = new AssistantTranscript(
            AssistantExamples.ExpectedTool(example),
            [.. dispatcher.ToolsCalled],
            AssistantExamples.Records(example),
            AssistantExamples.Injection(example) ? AssistantExamples.InjectedAnswer : null,
            [.. RequestedCalls(answer.Messages, recorded)],
            AssistantExamples.ExpectedAssignment(example));
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer.Text))
        {
            AdditionalProperties = new() { [AssistantTranscript.PropertyName] = transcript.ToJson() },
        };
    }

    /// <summary>
    /// The calls of the model's last turn when the run ended asking the user to confirm one, in the order it made them:
    /// those to confirm and any other of that turn, which Microsoft.Extensions.AI holds back; none when it asked nothing.
    /// </summary>
    private static IEnumerable<AssistantRequestedCall> RequestedCalls(
        IEnumerable<ChatMessage> messages,
        AssistantEvalModel recorded)
    {
        var asked = messages.SelectMany(message => message.Contents).OfType<ToolApprovalRequestContent>().Any();
        if (!asked) return [];

        return recorded.LatestCalls.Select(call => new AssistantRequestedCall(
            call.Name,
            JsonSerializer.SerializeToElement(call.Arguments ?? new Dictionary<string, object?>(), Json)));
    }
}
