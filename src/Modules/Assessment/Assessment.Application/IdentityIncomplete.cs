using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>
/// What the host answers on the module's routes for a token that names no person, before a handler runs
/// (<c>AddPersonRequirement</c>); declared here so the exported error codes list it (docs/adr/0027).
/// </summary>
public sealed record IdentityIncomplete()
    : ApiError(
        "assessment.identity-incomplete",
        "The access token names no person (its subject is missing or no Guid).",
        HttpStatusCode.Forbidden);
