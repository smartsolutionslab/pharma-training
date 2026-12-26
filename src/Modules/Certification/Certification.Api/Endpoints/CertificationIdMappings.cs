using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Certification's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class CertificationIdMappings
{
    extension(Guid id)
    {
        public PharmacyId ToPharmacyId() => PharmacyId.From(id);
    }
}
