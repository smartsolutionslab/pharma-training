using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReportProgress;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>The body as the command it sends; a value a factory refuses is answered with 400 <c>invalid-argument</c>.</summary>
internal static class ReportLearningProgressRequestMappings
{
    extension(ReportLearningProgressRequest request)
    {
        public ReportProgress ToReportProgress(
            LearningSessionIdentifier session,
            LearningCaller caller)
        {
            // A missing percent is a failed precondition like one out of range: 400 invalid-argument, never a silent 0.
            Ensure.That(request.Percent.GetValueOrDefault(), "percent").Satisfies(
                _ => request.Percent.HasValue,
                "percent is required.");

            return new ReportProgress(
                session,
                PersonIdentifier.From(caller.Person),
                ChapterIdentifier.From(request.ChapterId),
                ProgressPercent.From(request.Percent.GetValueOrDefault()));
        }
    }
}
