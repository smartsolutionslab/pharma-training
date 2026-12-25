using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>What Certification reads from <see cref="MembershipStartedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipStartedV1Mappings
{
    extension(MembershipStartedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public MembershipId ToMembershipId() => MembershipId.From(message.MembershipId);

        public PharmacyId ToPharmacyId() => PharmacyId.From(message.PharmacyId);

        public HolderName ToHolderName() => HolderName.From(message.DisplayName);

        /// <summary>When the membership started.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.StartedAt);
    }
}
