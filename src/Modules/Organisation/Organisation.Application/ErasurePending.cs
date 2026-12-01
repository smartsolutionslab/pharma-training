using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// The address or account belongs to a person whose erasure is pending (#513, owner decision 2): no invitation or
/// membership starts for them until the erasure is complete. It names no person or address.
/// </summary>
// TODO(#513): stub for the red-first tests; ErasureFailures.Pending() and the handlers answer it once implemented.
public sealed record ErasurePending()
    : ApiError(
        "organisation.erasure-pending",
        "The data of the person with this address or account is being erased. No invitation or membership can be started for them until the erasure is complete.",
        HttpStatusCode.Conflict);
