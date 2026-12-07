using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The caller reached a limit of the owning module (it answered 429).</summary>
public sealed record ModuleLimitReached() : ApiError(
    "assistant.module-limit-reached",
    "The caller has asked the module that owns this information too often; try again later.",
    HttpStatusCode.TooManyRequests);
