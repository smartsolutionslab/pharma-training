using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query naming people under D12's names (#721): a member whose type is a …PersonIdentifier under a name that
/// names no one, and Guids named …Identifier and …Identifiers. The model would choose each of them.
/// </summary>
public sealed record ProbeToolQueryNamingPeopleByIdentifier(
    ProbePersonIdentifier Subject,
    IReadOnlyList<Guid> LearnerIdentifiers,
    Guid OwnerIdentifier) : IQuery<Result<string, ApiError>>;
