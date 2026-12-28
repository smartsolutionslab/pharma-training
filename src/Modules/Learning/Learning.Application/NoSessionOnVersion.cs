using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record NoSessionOnVersion(ChapterIdentifier ChapterId)
    : ApiError(
        "learning.no-session-on-version",
        "You have no learning session on a course version that holds this chapter.",
        HttpStatusCode.Forbidden);
