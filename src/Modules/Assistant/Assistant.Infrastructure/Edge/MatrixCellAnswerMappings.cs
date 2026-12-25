using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class MatrixCellAnswerMappings
{
    extension(MatrixCellAnswer cell)
    {
        public AssistantOverdueCourseDto ToAssistantOverdueCourseDto(string courseTitle) =>
            new(cell.CourseId, courseTitle, cell.DueDate);
    }
}
