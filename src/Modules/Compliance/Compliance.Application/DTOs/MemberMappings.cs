using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

public static class MemberMappings
{
    extension(CurrentMembership membership)
    {
        /// <summary>The name the answers show: the contract requires one, and an erased person's (#115) is empty.</summary>
        public string ShownName()
        {
            Ensure.That(membership).IsNotNull();

            return membership.Name switch
            {
                MemberName name => name.Value,
                null => string.Empty,
            };
        }

        public ComplianceMemberDto ToDto()
        {
            Ensure.That(membership).IsNotNull();

            return new ComplianceMemberDto(
                membership.Person.Value,
                membership.ShownName(),
                membership.JobFunction.ToDto());
        }
    }
}
