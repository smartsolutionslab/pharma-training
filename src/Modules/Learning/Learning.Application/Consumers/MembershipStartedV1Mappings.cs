using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="MembershipStartedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipStartedV1Mappings
{
    extension(MembershipStartedV1 message)
    {
        public PersonIdentifier ToPersonIdentifier() => PersonIdentifier.From(message.PersonId);

        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);

        public MemberCopy ToMemberCopy() =>
            new()
            {
                Id = MembershipIdentifier.From(message.MembershipId),
                PersonId = PersonIdentifier.From(message.PersonId),
                PharmacyId = PharmacyIdentifier.From(message.PharmacyId),
            };
    }
}
