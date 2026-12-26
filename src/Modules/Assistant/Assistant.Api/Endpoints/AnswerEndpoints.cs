using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// The assistant's typed answer (#616 D13): <c>POST /assistant/answers</c> asks the assistant one question and answers
/// 200 with its text and the course chapters its searches found; nothing is created. A POST because every call asks the
/// model anew. Every signed-in user may ask, a limited number of times a minute and a day (docs/adr/0020); over it, 429
/// <c>assistant.answer-limit-reached</c> and the model is not asked. The panel's conversation stays on the AG-UI stream.
/// </summary>
public sealed class AnswerEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost(
            "/answers",
            async (AskTheAssistantRequest request, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                request.Question is { } question
                    ? (await dispatcher.QueryAsync(
                        new AskTheAssistant(question, request.PharmacyId),
                        cancellationToken)).ToHttpResult()
                    : AssistantFailures.InvalidQuestion().ToProblem())
            .RequireAuthorization()
            .RequireUserRateLimit(AssistantLimits.Answers);
    }
}
