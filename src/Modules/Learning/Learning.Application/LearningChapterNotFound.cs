using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

public sealed record LearningChapterNotFound(ChapterIdentifier Id)
    : ApiError("learning.chapter-not-found", "Learning holds no such chapter.", HttpStatusCode.NotFound);
