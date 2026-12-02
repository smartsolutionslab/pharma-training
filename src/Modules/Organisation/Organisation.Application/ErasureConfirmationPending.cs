using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// The erasure's confirmation is not handled yet, so Organisation has not forgotten the person and its step
/// <c>keycloak</c> is not recorded (#573's review): the erasure keeps holding the person until then. It names no person.
/// </summary>
public sealed record ErasureConfirmationPending()
    : ApiError(
        "organisation.erasure-confirmation-pending",
        "This erasure's confirmation has not been handled yet. Record the step once it has been.",
        HttpStatusCode.Conflict);
