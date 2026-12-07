using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The owning module refused the caller (it answered 401 or 403).</summary>
public sealed record ModuleRefused() : ApiError(
    "assistant.module-refused",
    "The module that owns this information refused the caller.",
    HttpStatusCode.Forbidden);
