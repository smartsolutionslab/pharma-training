using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class MembersAnswerMappings
{
    extension(MembersAnswer members)
    {
        public PagedResult<PharmacyMember> ToPharmacyMemberPage() => new(
            [.. members.Items.Select(member => member.ToPharmacyMember())],
            members.TotalCount,
            members.Page,
            members.PageSize);
    }
}
