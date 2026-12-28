using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

internal static class AskTheAssistantRequestMappings
{
    extension(AskTheAssistantRequest request)
    {
        /// <summary>The query, or false where the body leaves out the question.</summary>
        public bool TryToAskTheAssistant([NotNullWhen(true)] out AskTheAssistant? query)
        {
            query = null;
            if (request.Question is not { } question) return false;

            query = new AskTheAssistant(
                AssistantQuestion.From(question),
                request.PharmacyId is { } pharmacy ? PharmacyIdentifier.From(pharmacy) : null);
            return true;
        }
    }
}
