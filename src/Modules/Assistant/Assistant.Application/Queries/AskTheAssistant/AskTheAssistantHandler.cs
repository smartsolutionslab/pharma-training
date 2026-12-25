using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;

/// <summary>
/// Refuses a blank question, or one over <see cref="AskTheAssistant.MaximumQuestionLength"/> characters, before the
/// model is asked; otherwise runs the assistant on the question alone, with the pharmacy's context message before it
/// (#616 D12), and answers what the run said, parsed into <see cref="AssistantAnswerDto"/>. An empty answer is the
/// model's failure, <c>assistant.no-answer</c>. The run is recorded with the question's pharmacy, the empty Guid
/// counting as none, so its tools read only in that pharmacy (<see cref="AssistantRun"/>, #684).
/// </summary>
public sealed class AskTheAssistantHandler(
    IChatClient model,
    IDispatcher dispatcher,
    AssistantRun run)
    : IQueryHandler<AskTheAssistant, Result<AssistantAnswerDto, ApiError>>
{
    public async Task<Result<AssistantAnswerDto, ApiError>> HandleAsync(
        AskTheAssistant query,
        CancellationToken cancellationToken)
    {
        Ensure.That(query).IsNotNull();

        if (string.IsNullOrWhiteSpace(query.Question) || query.Question.Length > AskTheAssistant.MaximumQuestionLength)
        {
            return Failure(AssistantFailures.InvalidQuestion());
        }

        // The tools this run sends stay in the question's pharmacy, or in none for none or the empty Guid (#684).
        var pharmacy = query.Pharmacy is { } selected && selected != Guid.Empty
            ? Option<Guid>.Some(selected)
            : Option<Guid>.None;
        run.StartAgentRun(pharmacy);
        IEnumerable<ChatMessage> conversation = [new ChatMessage(ChatRole.User, query.Question)];
        var messages = PharmacyContext.Before(pharmacy, conversation);
        var response = await AssistantAgent.CreateAnswering(model, dispatcher).RunAsync(
            messages,
            cancellationToken: cancellationToken);
        var answer = response.ToAssistantAnswerDto();
        if (answer.Text.Length == 0) return Failure(AssistantFailures.NoAnswer());

        return Success(answer);
    }
}
