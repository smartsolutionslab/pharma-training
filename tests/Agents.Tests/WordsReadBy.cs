using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query that acts for a person, as many of a module's do: the caller is the reader, never the model's choice.</summary>
public sealed record WordsReadBy(
    string Text,
    [ActingPerson] Reader ReadBy) : IQuery<Result<string, ApiError>>;
