using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record InvalidThumbnailFile()
    : ApiError(
        "editorial.invalid-thumbnail-file",
        "A thumbnail is the blob name a thumbnail upload for this version answered, never a URL.",
        HttpStatusCode.BadRequest);
