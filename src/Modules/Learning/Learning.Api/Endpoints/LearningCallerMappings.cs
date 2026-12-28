using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Queries.GetChapterMedia;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Queries.GetLearningSession;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>The caller and what the route names, as the queries the endpoints send.</summary>
internal static class LearningCallerMappings
{
    extension(LearningCaller caller)
    {
        public GetLearningSession ToGetLearningSession(LearningSessionIdentifier session) =>
            new(session, PersonIdentifier.From(caller.Person));

        public GetChapterMedia ToGetChapterMedia(ChapterIdentifier chapter) =>
            new(chapter, PersonIdentifier.From(caller.Person));
    }
}
