namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A member's row, without a name once the person is erased (#115); the member's id is not read.</summary>
[HoldsPrimitives("Compliance's JSON for a row of the matrix; MatrixMemberAnswerMappings reads it.")]
internal sealed record MatrixMemberAnswer(
    string? Name,
    IReadOnlyList<MatrixCellAnswer> Cells);
