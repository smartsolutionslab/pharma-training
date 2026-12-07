using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A query made a tool with <c>DispatcherTool.ForConfirmedCommand</c>: a query needs no confirmation.</summary>
public sealed record ProbeConfirmedToolQuery(string Text) : IQuery<Result<string, ApiError>>;
