using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Organisation's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class OrganisationIdMappings
{
    extension(Guid id)
    {
        public ErasureId ToErasureId() => ErasureId.From(id);

        public MembershipId ToMembershipId() => MembershipId.From(id);

        public PharmacyId ToPharmacyId() => PharmacyId.From(id);
    }
}
