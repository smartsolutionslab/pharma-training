using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query that holds another of itself: the acting person of the one it holds is nested, and it cannot be a tool.</summary>
public sealed record WordsReadEarlier(
    [ActingPerson] Guid ReadBy,
    WordsReadEarlier? Earlier) : IQuery<Result<string, ApiError>>;
