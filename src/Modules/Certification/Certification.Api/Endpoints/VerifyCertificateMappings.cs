using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Queries.VerifyCertificate;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;

internal static class VerifyCertificateMappings
{
    extension(string code)
    {
        /// <summary>A malformed code becomes none, not a 400: it answers the same 404 as one that finds nothing (docs/adr/0029).</summary>
        public VerifyCertificate ToVerifyCertificate() =>
            new(VerificationCode.TryFrom(code, out var valid) ? valid : null);
    }
}
