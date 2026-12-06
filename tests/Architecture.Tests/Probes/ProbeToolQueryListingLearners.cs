using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A tool's query holding a list of people, none marked as chosen: the model would choose them.</summary>
public sealed record ProbeToolQueryListingLearners(IReadOnlyList<ProbePersonId> Learners) : IQuery<Result<string, ApiError>>;
