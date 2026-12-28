using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>What Certification reads from <see cref="MembershipStartedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipStartedV1Mappings
{
    extension(MembershipStartedV1 message)
    {
        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);

        public PharmacyIdentifier ToPharmacyIdentifier() => PharmacyIdentifier.From(message.PharmacyId);

        public HolderName ToHolderName() => HolderName.From(message.DisplayName);

        /// <summary>When the membership started.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.StartedAt);
    }
}
