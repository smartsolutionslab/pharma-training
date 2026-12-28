using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// The account's address as Keycloak reports it, with whether Keycloak verified it. Whoever dispatches a command that needs a
/// verified address says whether it is; the use case decides.
/// </summary>
public sealed record AccountEmail : IValueObject<EmailAddress>
{
    private AccountEmail(
        EmailAddress value,
        EmailVerification verification)
    {
        Value = value;
        Verification = verification;
    }

    public EmailAddress Value { get; }

    public EmailVerification Verification { get; }

    public static AccountEmail From(
        EmailAddress address,
        EmailVerification verification)
    {
        Ensure.That(address).IsNotNull();
        return new AccountEmail(address, verification);
    }

    public override string ToString() => Value.ToString();
}
