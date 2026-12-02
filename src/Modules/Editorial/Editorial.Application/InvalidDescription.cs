using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

public sealed record InvalidDescription()
    : ApiError(
        "editorial.invalid-description",
        "A description is 1 to 500 characters of plain text.",
        HttpStatusCode.BadRequest);
