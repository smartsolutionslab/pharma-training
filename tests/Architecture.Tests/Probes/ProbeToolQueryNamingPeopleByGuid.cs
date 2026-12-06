using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query naming people by plain Guids whose names say they are people: the model would choose each of them,
/// though no type ends in PersonId.
/// </summary>
public sealed record ProbeToolQueryNamingPeopleByGuid(
    Guid Learner,
    Guid Person,
    Guid Member,
    Guid Employee,
    Guid Owner,
    Guid ContactPerson,
    Guid PharmacyMember,
    Guid LearnerId,
    Guid Caller,
    Option<Guid> Approver,
    Guid UserId,
    Guid Manager,
    Guid Editor,
    Guid Author,
    Guid Founder) : IQuery<Result<string, ApiError>>;
