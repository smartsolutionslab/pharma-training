namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>Whether Keycloak verified an account's address; an unverified one proves nothing about who holds the account.</summary>
public enum EmailVerification
{
    Unverified,
    Verified,
}
