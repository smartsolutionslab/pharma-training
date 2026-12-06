using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query naming people by a Guid value object not named PersonId and by collections of Guids: the model would
/// choose each of them.
/// </summary>
public sealed record ProbeToolQueryNamingPeopleByValueObject(
    ProbeLearnerRef Learner,
    IReadOnlyList<Guid> Members,
    IReadOnlyList<Guid> OwnerIds,
    IReadOnlyList<ProbeLearnerRef> People) : IQuery<Result<string, ApiError>>;
