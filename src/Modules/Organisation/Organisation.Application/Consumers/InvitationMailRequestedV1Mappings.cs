using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>What Organisation reads from <see cref="InvitationMailRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class InvitationMailRequestedV1Mappings
{
    extension(InvitationMailRequestedV1 message)
    {
        public PharmacyIdentifier ToPharmacyIdentifier() => PharmacyIdentifier.From(message.PharmacyId);

        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);
    }
}
