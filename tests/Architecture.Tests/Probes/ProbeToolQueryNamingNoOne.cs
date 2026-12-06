using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>
/// A tool's query whose members only look like people: ids of things, a person's name as text, a count, and names that
/// merely contain a role. The model may choose every one of them.
/// </summary>
public sealed record ProbeToolQueryNamingNoOne(
    Guid Id,
    Guid PharmacyId,
    Guid SessionId,
    Guid Version,
    string Learner,
    int MemberCount,
    Guid Membership,
    Guid Remember,
    string SortBy) : IQuery<Result<string, ApiError>>;
