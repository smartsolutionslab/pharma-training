namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>One attempt at an examination's test. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record AttemptIdentifier : IValueObject<Guid>
{
    private AttemptIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static AttemptIdentifier New() => new(Guid.CreateVersion7());

    public static AttemptIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new AttemptIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
