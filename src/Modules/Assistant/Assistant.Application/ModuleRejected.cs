using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The owning module rejected the request (it answered 400, 409, 413 or 422).</summary>
public sealed record ModuleRejected() : ApiError(
    "assistant.module-rejected",
    "The module that owns this information rejected the request.",
    HttpStatusCode.BadRequest);
