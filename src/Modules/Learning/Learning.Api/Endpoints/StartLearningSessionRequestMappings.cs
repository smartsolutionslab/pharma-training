using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.StartLearningSession;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>The body as the command it sends; a value a factory refuses is answered with 400 <c>invalid-argument</c>.</summary>
internal static class StartLearningSessionRequestMappings
{
    extension(StartLearningSessionRequest request)
    {
        public StartLearningSession ToStartLearningSession(LearningCaller caller) =>
            new(PersonIdentifier.From(caller.Person), CourseVersionIdentifier.From(request.CourseVersionId));
    }
}
