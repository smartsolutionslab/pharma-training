namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>An invitation taken back before anyone accepted it; the invited person's erasure forgets its address (#115).</summary>
public sealed record RevokedMembership(EmailAddress? Email);
