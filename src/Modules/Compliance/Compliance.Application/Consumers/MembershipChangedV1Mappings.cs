using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="MembershipChangedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipChangedV1Mappings
{
    extension(MembershipChangedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public MembershipId ToMembershipId() => MembershipId.From(message.MembershipId);

        public MembershipVersion ToMembershipVersion() => MembershipVersion.From(message.Version);

        public PharmacyId ToPharmacyId() => PharmacyId.From(message.PharmacyId);

        public MemberName ToMemberName() => MemberName.From(message.DisplayName);
    }
}
