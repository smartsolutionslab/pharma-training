using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.StartAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.SubmitAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetAttemptResult;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationBySession;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetStartedAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;

/// <summary>
/// The examination routes without a body: what the route names, already bound as Assessment's own identifier, becomes
/// the use case's request for the calling learner.
/// </summary>
public static class ExaminationRouteMappings
{
    extension(LearningSessionIdentifier session)
    {
        public GetExaminationBySession ToGetExaminationBySession(AssessmentCaller caller) =>
            new(session, caller.ToPersonIdentifier());
    }

    extension(ExaminationIdentifier examination)
    {
        public StartAttempt ToStartAttempt(AssessmentCaller caller) => new(examination, caller.ToPersonIdentifier());

        public SubmitAttempt ToSubmitAttempt(AssessmentCaller caller) => new(examination, caller.ToPersonIdentifier());

        public GetStartedAttempt ToGetStartedAttempt(
            AttemptIdentifier attempt,
            AssessmentCaller caller) => new(examination, attempt, caller.ToPersonIdentifier());

        public GetAttemptResult ToGetAttemptResult(
            AttemptIdentifier attempt,
            AssessmentCaller caller) => new(examination, attempt, caller.ToPersonIdentifier());
    }
}
