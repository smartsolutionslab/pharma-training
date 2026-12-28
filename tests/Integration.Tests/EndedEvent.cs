namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>Organisation's <c>MembershipEndedV1</c> as it is sent.</summary>
internal sealed record EndedEvent(
    Guid MembershipId,
    Guid PersonId,
    Guid PharmacyId,
    DateTimeOffset EndedAt,
    EventMetadata Metadata);
