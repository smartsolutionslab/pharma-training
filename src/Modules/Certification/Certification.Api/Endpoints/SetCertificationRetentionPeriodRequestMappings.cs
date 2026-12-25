using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.SetRetentionPeriod;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;

/// <summary>The values the body names, made by their factories; what a refused one answers is the endpoint's to say.</summary>
internal static class SetCertificationRetentionPeriodRequestMappings
{
    extension(SetCertificationRetentionPeriodRequest request)
    {
        public RequestedRetentionYears ToRequestedRetentionYears() => RequestedRetentionYears.From(request.Years);
    }
}
