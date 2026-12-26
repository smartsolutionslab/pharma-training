using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class ReportLearningProgressRequestMappings
{
    extension(ReportLearningProgressRequest request)
    {
        public ChapterId ToChapterId() => ChapterId.From(request.ChapterId);

        public ProgressPercent ToProgressPercent() => ProgressPercent.From(request.Percent.GetValueOrDefault());
    }
}
