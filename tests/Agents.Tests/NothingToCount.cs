using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

public sealed record NothingToCount() : ApiError(
    "samples.nothing-to-count",
    "There are no words to count.",
    HttpStatusCode.BadRequest);
