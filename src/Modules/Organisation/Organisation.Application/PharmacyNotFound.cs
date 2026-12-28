using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

public sealed record PharmacyNotFound(PharmacyIdentifier Id)
    : ApiError(
        "organisation.pharmacy-not-found",
        "There is no pharmacy of yours with this id.",
        HttpStatusCode.NotFound);
