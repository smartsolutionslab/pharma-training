namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A cell of a member's row: the course, its state and its due date.</summary>
[HoldsPrimitives("Compliance's JSON for a cell of the matrix; MatrixCellAnswerMappings reads it.")]
internal sealed record MatrixCellAnswer(
    Guid CourseId,
    string State,
    DateOnly DueDate)
{
    private const string Overdue = "Overdue";

    /// <summary>
    /// The states Compliance's matrix names for a cell (its <c>ComplianceAssignmentState</c>), by exact name; any other
    /// means the contract broke, and the assistant never takes it for not overdue.
    /// </summary>
    private static readonly HashSet<string> MatrixStates = new(
        ["Open", "InProgress", "Locked", Overdue, "Completed", "CompletedLate"],
        StringComparer.Ordinal);

    public bool IsKnown => MatrixStates.Contains(State);

    public bool IsOverdue => string.Equals(State, Overdue, StringComparison.Ordinal);
}
