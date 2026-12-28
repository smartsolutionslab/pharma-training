namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>The name of an advisory lock an erasure takes; <see cref="ErasureLocks"/> makes them.</summary>
public sealed record ErasureLockKey : IValueObject<string>
{
    private ErasureLockKey(string value) => Value = value;

    public string Value { get; }

    public static ErasureLockKey From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new ErasureLockKey(value);
    }

    public override string ToString() => Value;
}
