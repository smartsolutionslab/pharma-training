using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;

/// <summary>
/// Refuses a blank question, or one over <see cref="AssistantQuestion.MaximumLength"/> characters, before the
/// model is asked; otherwise runs the assistant on the question alone, with the pharmacy's context message before it
/// (#616 D12), and answers what the run said, parsed into <see cref="AssistantAnswerDto"/>. An empty answer is the
/// model's failure, <c>assistant.no-answer</c>. The run is recorded with the question's pharmacy, if any, so its
/// tools read only in that pharmacy (<see cref="AssistantRun"/>, #684).
/// </summary>
public sealed class AskTheAssistantHandler(
    IChatClient model,
    IDispatcher dispatcher,
    AssistantRun run)
    : IQueryHandler<AskTheAssistant, Result<AssistantAnswerDto>>
{
    public async Task<Result<AssistantAnswerDto>> HandleAsync(
        AskTheAssistant query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        var (question, pharmacy) = query;
        if (!question.CanBeAsked) return AssistantFailures.InvalidQuestion();

        // The tools this run sends stay in the question's pharmacy, or in none where it names none (#684).
        run.StartAgentRun(pharmacy);
        IEnumerable<ChatMessage> conversation = [new ChatMessage(ChatRole.User, question.Value)];
        var messages = PharmacyContext.Before(pharmacy, conversation);
        var response = await AssistantAgent.CreateAnswering(model, dispatcher).RunAsync(
            messages,
            cancellationToken: cancellationToken);
        var answer = response.ToAssistantAnswerDto();
        if (answer.Text.Length == 0) return AssistantFailures.NoAnswer();

        return answer;
    }
}
