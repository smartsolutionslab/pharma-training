using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

public sealed record NothingToCount() : ApiError(
    "assistant.nothing-to-count",
    "There are no words to count.",
    HttpStatusCode.BadRequest);
