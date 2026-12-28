using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>No examination of the caller's: an unknown one and another person's are answered alike, since examination ids are derivable.</summary>
public sealed record ExaminationNotFound(ExaminationIdentifier Id)
    : ApiError("assessment.examination-not-found", "There is no such examination of yours.", HttpStatusCode.NotFound);
