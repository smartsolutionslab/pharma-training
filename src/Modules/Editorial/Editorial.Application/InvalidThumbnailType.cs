using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record InvalidThumbnailType()
    : ApiError(
        "editorial.invalid-thumbnail-type",
        "A thumbnail is a Png, Jpeg or Webp image.",
        HttpStatusCode.BadRequest);
