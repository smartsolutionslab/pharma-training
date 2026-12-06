using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A query whose acting person is text, which no caller's subject can become: it cannot be a tool.</summary>
public sealed record ReadAsText(
    string Text,
    [ActingPerson] string ReadBy) : IQuery<Result<string, ApiError>>;
