namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>Organisation's <c>MembershipStartedV1</c> as it is sent.</summary>
internal sealed record StartedEvent(
    Guid MembershipId,
    Guid PersonId,
    Guid PharmacyId,
    string DisplayName,
    string JobFunction,
    string Role,
    DateTimeOffset StartedAt,
    EventMetadata Metadata);
