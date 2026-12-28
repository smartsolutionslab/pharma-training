namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>How many erasures one support account requested within the alert's window (#514).</summary>
public sealed record RequestedErasureCount : IValueObject<int>
{
    private RequestedErasureCount(int value) => Value = value;

    public int Value { get; }

    public static RequestedErasureCount From(int value)
    {
        Ensure.That(value).AtLeast(0);
        return new RequestedErasureCount(value);
    }

    public RequestedErasureCount Next() => new(Value + 1);
}
