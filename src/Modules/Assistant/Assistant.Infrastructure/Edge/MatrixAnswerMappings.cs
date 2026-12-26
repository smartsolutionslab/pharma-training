using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class MatrixAnswerMappings
{
    extension(MatrixAnswer matrix)
    {
        /// <summary>The matrix's counts over the whole team, and those of its page's members who have an overdue course.</summary>
        public AssistantTeamOverdueDto ToAssistantTeamOverdueDto(IReadOnlyList<AssistantOverdueMemberDto> members)
        {
            var page = new PagedResult<AssistantOverdueMemberDto>(
                members,
                matrix.Members.TotalCount,
                matrix.Members.Page,
                matrix.Members.PageSize);
            return new AssistantTeamOverdueDto(matrix.OverdueAssignments, matrix.Assignments, page);
        }
    }
}
