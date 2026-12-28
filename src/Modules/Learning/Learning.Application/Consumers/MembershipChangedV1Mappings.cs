using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="MembershipChangedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipChangedV1Mappings
{
    extension(MembershipChangedV1 message)
    {
        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);

        public MembershipVersion ToMembershipVersion() => MembershipVersion.From(message.Version);

        public MembershipChangeCopy ToMembershipChangeCopy() =>
            new()
            {
                MembershipId = MembershipIdentifier.From(message.MembershipId),
                Version = MembershipVersion.From(message.Version),
                PersonId = PersonIdentifier.From(message.PersonId),
                PharmacyId = PharmacyIdentifier.From(message.PharmacyId),
            };
    }
}
