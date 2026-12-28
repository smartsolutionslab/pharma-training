using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.AskTheAssistant;

/// <summary>
/// One question to the assistant, answered as a typed answer with its sources (#616 D13): a query, since it changes
/// nothing, sent from a POST because every call asks the model anew. The question is at most
/// <see cref="AssistantQuestion.MaximumLength"/> characters and not blank; <paramref name="Pharmacy"/> is the pharmacy
/// the user selected in the app, if any, and the only one the run's tools may read in: with none they may read in none
/// (<see cref="AssistantRun"/>, #684).
/// </summary>
public sealed record AskTheAssistant(
    AssistantQuestion Question,
    PharmacyIdentifier? Pharmacy) : IQuery<Result<AssistantAnswerDto>>;
