using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record ThumbnailNotAccepted()
    : ApiError(
        "editorial.thumbnail-not-accepted",
        "The file is not a PNG, JPEG or WebP image of at most 2 MiB.",
        HttpStatusCode.BadRequest);
