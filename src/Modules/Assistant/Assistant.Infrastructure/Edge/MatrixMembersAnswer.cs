namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>The matrix's page of members.</summary>
internal sealed record MatrixMembersAnswer(
    IReadOnlyList<MatrixMemberAnswer> Items,
    int TotalCount,
    int Page,
    int PageSize);
