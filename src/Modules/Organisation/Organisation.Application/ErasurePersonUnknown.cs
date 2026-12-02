using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// The erasure no longer knows whose it is (its confirmation was handled before #539), so whether the account is gone
/// cannot be checked, and its step <c>keycloak</c> is not recorded (#559).
/// </summary>
public sealed record ErasurePersonUnknown()
    : ApiError(
        "organisation.erasure-person-unknown",
        "This erasure no longer knows whose it is, so the removal of the account cannot be checked.",
        HttpStatusCode.Conflict);
