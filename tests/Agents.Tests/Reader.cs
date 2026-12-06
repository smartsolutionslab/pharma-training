namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A person's identity, as a module's is: a value object over a Guid, created only through its factory.</summary>
public sealed record Reader : IValueObject<Guid>
{
    private Reader(Guid value) => Value = value;

    public Guid Value { get; }

    public static Reader From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();

        return new Reader(value);
    }
}
