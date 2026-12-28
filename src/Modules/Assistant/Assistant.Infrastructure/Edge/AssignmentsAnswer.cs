namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A page of the caller's assignments from Compliance.</summary>
[HoldsPrimitives("Compliance's JSON for a page of the caller's assignments; AssignmentsAnswerMappings reads it.")]
internal sealed record AssignmentsAnswer(
    IReadOnlyList<AssignmentAnswer> Items,
    int TotalCount,
    int Page,
    int PageSize) : IAnswer
{
    public bool IsWhole => Items.All(assignment => assignment is not null);
}
