using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;

public static class MemberMappings
{
    extension(CurrentMembership membership)
    {
        public ComplianceMemberDto ToDto()
        {
            Ensure.That(membership).IsNotNull();

            return new ComplianceMemberDto(
                membership.Person.Value,
                membership.Name?.Value ?? string.Empty,
                membership.JobFunction.ToDto());
        }
    }
}
