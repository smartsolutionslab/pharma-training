using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record ChapterHasNoMedia(ChapterIdentifier ChapterId)
    : ApiError(
        "learning.chapter-has-no-media",
        "The chapter is a text chapter; it has no PDF or video.",
        HttpStatusCode.NotFound);
