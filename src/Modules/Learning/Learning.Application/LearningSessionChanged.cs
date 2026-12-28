using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>Another report on the session was stored since this one loaded it; reporting again is safe.</summary>
public sealed record LearningSessionChanged(LearningSessionIdentifier Id)
    : ApiError(
        "learning.session-changed",
        "The learning session changed in the meantime; report again.",
        HttpStatusCode.Conflict);
