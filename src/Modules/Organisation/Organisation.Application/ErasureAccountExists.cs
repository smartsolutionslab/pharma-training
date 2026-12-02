using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// Keycloak still has an account for the erased person, so the erasure's step <c>keycloak</c> is not recorded (#559): an
/// administrator removes the account first (README runbook). It names no person.
/// </summary>
public sealed record ErasureAccountExists()
    : ApiError(
        "organisation.erasure-account-exists",
        "The account of the person being erased still exists. Remove it first, then record the step again.",
        HttpStatusCode.Conflict);
