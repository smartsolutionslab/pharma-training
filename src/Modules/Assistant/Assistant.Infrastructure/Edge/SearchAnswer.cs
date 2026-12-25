namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>Editorial's search answer, as far as the assistant reads it.</summary>
internal sealed record SearchAnswer(IReadOnlyList<PassageAnswer> Passages) : IAnswer
{
    public bool IsWhole => Passages.All(passage => passage is not null);
}
