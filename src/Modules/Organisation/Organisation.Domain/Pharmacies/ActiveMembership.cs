namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>A member of the pharmacy: its founder, or someone who accepted their invitation.</summary>
public sealed record ActiveMembership(
    PersonIdentifier Person,
    DisplayName Name,
    EmailAddress Email,
    Timestamp StartedAt);
