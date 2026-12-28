namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>Compliance's team matrix, as far as the assistant reads it.</summary>
[HoldsPrimitives("Compliance's JSON for a team's matrix; MatrixAnswerMappings reads it.")]
internal sealed record MatrixAnswer(
    IReadOnlyList<MatrixCourseAnswer> Courses,
    MatrixMembersAnswer Members,
    int Assignments,
    int OverdueAssignments) : IAnswer
{
    public bool IsWhole =>
        Courses.All(course => course is not null)
        && Members.Items.All(member => member is not null && member.Cells.All(cell => cell is not null));
}
