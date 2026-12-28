using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.SetRetentionPeriod;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;

public static class SetCertificationRetentionPeriodRequestMappings
{
    extension(SetCertificationRetentionPeriodRequest request)
    {
        /// <summary>Years that are missing or no period become none: the handler refuses them, after the caller's access (#422).</summary>
        public SetRetentionPeriod ToSetRetentionPeriod(
            PharmacyIdentifier pharmacy,
            CertificationCaller caller)
        {
            var period = request.Years is { } years && RetentionPeriod.TryFrom(years, out var valid) ? valid : null;
            return new SetRetentionPeriod(pharmacy, period, PersonIdentifier.From(caller.Person));
        }
    }
}
