using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="MembershipEndedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipEndedV1Mappings
{
    extension(MembershipEndedV1 message)
    {
        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);

        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        public PharmacyIdentifier ToPharmacyIdentifier() => PharmacyIdentifier.From(message.PharmacyId);
    }
}
