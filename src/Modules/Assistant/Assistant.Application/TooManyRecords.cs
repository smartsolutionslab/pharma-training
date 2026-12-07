using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// The pharmacy's members or the catalog's courses are more than the assistant reads, so a name or title it matched
/// may match another record it never read: it assigns nothing, and the user assigns on the compliance page.
/// </summary>
public sealed record TooManyRecords() : ApiError(
    "assistant.too-many-records",
    "The pharmacy's members or the catalog's courses are more than the assistant reads; assign the course on the compliance page.",
    HttpStatusCode.UnprocessableEntity);
