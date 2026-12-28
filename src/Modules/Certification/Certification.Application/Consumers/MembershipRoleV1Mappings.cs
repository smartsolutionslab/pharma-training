using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>Organisation's roles as Certification holds them; the consumers' guard refuses an undefined value first.</summary>
internal static class MembershipRoleV1Mappings
{
    extension(MembershipRoleV1 role)
    {
        public MembershipRole ToMembershipRole() => role switch
        {
            MembershipRoleV1.Manager => MembershipRole.Manager,
            MembershipRoleV1.Employee => MembershipRole.Employee,
            _ => throw new InvalidOperationException($"Role {role} has no counterpart in Certification."),
        };
    }
}
