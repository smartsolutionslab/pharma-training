using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record LearningSessionNotFound(LearningSessionIdentifier Id)
    : ApiError("learning.session-not-found", "You have no such learning session.", HttpStatusCode.NotFound);
