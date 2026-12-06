using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query that acts for a person held as a raw Guid, as some of a module's queries hold the caller.</summary>
public sealed record WordsReadByGuid(
    string Text,
    [ActingPerson] Guid ReadBy) : IQuery<Result<string, ApiError>>;
