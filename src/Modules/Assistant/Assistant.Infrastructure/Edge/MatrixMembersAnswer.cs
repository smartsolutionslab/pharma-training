namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>The matrix's page of members.</summary>
[HoldsPrimitives("Compliance's JSON for the matrix's page of rows; MatrixAnswerMappings reads it.")]
internal sealed record MatrixMembersAnswer(
    IReadOnlyList<MatrixMemberAnswer> Items,
    int TotalCount,
    int Page,
    int PageSize);
