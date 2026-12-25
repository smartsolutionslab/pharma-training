using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="MembershipChangedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipChangedV1Mappings
{
    extension(MembershipChangedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public MembershipId ToMembershipId() => MembershipId.From(message.MembershipId);

        public MembershipVersion ToMembershipVersion() => MembershipVersion.From(message.Version);
    }
}
