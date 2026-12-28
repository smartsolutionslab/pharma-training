namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>Compliance's outcome of an assignment, as far as the assistant reads it.</summary>
internal sealed record AssignAnswer(
    IReadOnlyList<AssignedAnswer> Assigned,
    IReadOnlyList<RefusedAnswer> Refused) : IAnswer
{
    public bool IsWhole =>
        Assigned.All(assigned => assigned is not null && assigned.PersonId != Guid.Empty)
        && Refused.All(refused => refused is not null && refused.PersonId != Guid.Empty);
}
