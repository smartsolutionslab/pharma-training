using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// The owning module could not answer: a server error, a timeout, no connection, or an answer the assistant cannot read.
/// </summary>
public sealed record ModuleUnavailable() : ApiError(
    "assistant.module-unavailable",
    "The module that owns this information is not available right now.",
    HttpStatusCode.ServiceUnavailable);
