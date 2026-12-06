using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query whose person sits inside a value it holds, unmarked.</summary>
public sealed record ProbeToolQueryNestingAPerson(
    string Text,
    ProbeToolFilter Filter) : IQuery<Result<string, ApiError>>;
