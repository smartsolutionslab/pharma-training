namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Progress;

/// <summary>A learning session's identity, as Learning minted it. An empty Guid is never one.</summary>
public sealed record LearningSessionIdentifier : IValueObject<Guid>
{
    private LearningSessionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static LearningSessionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new LearningSessionIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
