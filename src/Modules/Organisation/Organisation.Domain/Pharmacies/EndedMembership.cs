namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>
/// Someone who was a member. The person's erasure forgets the name and the address (#115); the PersonIdentifier stays behind as
/// the pseudonym.
/// </summary>
public sealed record EndedMembership(
    PersonIdentifier Person,
    DisplayName? Name,
    EmailAddress? Email,
    Timestamp StartedAt,
    Timestamp EndedAt);
