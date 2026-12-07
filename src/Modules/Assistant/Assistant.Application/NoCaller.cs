using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>A call to another module outside an HTTP request with a bearer token: nothing is sent (#616 D10).</summary>
public sealed record NoCaller() : ApiError(
    "assistant.no-caller",
    "Only a signed-in caller's request can ask another module; there is none.",
    HttpStatusCode.Unauthorized);
