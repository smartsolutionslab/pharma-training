using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record ChapterMediaNotReady(ChapterIdentifier ChapterId)
    : ApiError(
        "learning.media-not-ready",
        "The chapter's file has not been copied into Learning yet; ask again shortly.",
        HttpStatusCode.Conflict);
