using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class MatrixMemberAnswerMappings
{
    extension(MatrixMemberAnswer member)
    {
        public AssistantOverdueMemberDto ToAssistantOverdueMemberDto(IReadOnlyList<AssistantOverdueCourseDto> overdue) =>
            new(member.Name, overdue);
    }
}
