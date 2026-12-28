namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A member's row, without a name once the person is erased (#115); the member's id is not read.</summary>
internal sealed record MatrixMemberAnswer(
    string? Name,
    IReadOnlyList<MatrixCellAnswer> Cells);
