using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="MembershipEndedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipEndedV1Mappings
{
    extension(MembershipEndedV1 message)
    {
        public MembershipId ToMembershipId() => MembershipId.From(message.MembershipId);

        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public PharmacyId ToPharmacyId() => PharmacyId.From(message.PharmacyId);
    }
}
