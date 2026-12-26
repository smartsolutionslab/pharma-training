using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="MembershipStartedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipStartedV1Mappings
{
    extension(MembershipStartedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public MembershipId ToMembershipId() => MembershipId.From(message.MembershipId);

        public PharmacyId ToPharmacyId() => PharmacyId.From(message.PharmacyId);

        public MemberName ToMemberName() => MemberName.From(message.DisplayName);
    }
}
