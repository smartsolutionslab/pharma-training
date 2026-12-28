namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

/// <summary>Requesting an invitation mail beyond the pharmacy's daily cap; it may again from <paramref name="RetryAt"/>, the next 00:00 UTC; refused at <paramref name="RefusedAt"/>, on the clock <paramref name="RetryAt"/> was computed on.</summary>
public sealed record TooManyInvitationsToday(
    PharmacyIdentifier Pharmacy,
    Timestamp RetryAt,
    Timestamp RefusedAt)
    : DomainError(
        "organisation.too-many-invitations-today",
        "The pharmacy has sent as many invitation mails today as it may; try again later.");
