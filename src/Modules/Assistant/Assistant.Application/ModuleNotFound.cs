using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>The owning module found nothing to answer with (it answered 404).</summary>
public sealed record ModuleNotFound() : ApiError(
    "assistant.module-not-found",
    "The module that owns this information found nothing for it.",
    HttpStatusCode.NotFound);
