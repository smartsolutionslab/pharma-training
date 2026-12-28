namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>
/// Someone who was a member. The person's erasure forgets the name and the address (#115); the PersonId stays behind as
/// the pseudonym.
/// </summary>
public sealed record EndedMembership(
    PersonId Person,
    DisplayName? Name,
    EmailAddress? Email,
    Timestamp StartedAt,
    Timestamp EndedAt);
