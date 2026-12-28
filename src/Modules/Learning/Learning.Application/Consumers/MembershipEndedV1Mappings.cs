using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="MembershipEndedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class MembershipEndedV1Mappings
{
    extension(MembershipEndedV1 message)
    {
        public MembershipIdentifier ToMembershipIdentifier() => MembershipIdentifier.From(message.MembershipId);
    }
}
