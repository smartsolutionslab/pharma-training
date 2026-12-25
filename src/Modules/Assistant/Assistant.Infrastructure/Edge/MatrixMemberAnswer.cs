namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A member's row; the member's id is not read.</summary>
internal sealed record MatrixMemberAnswer(
    string Name,
    IReadOnlyList<MatrixCellAnswer> Cells);
