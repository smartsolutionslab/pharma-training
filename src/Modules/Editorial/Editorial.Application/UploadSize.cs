namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>The most bytes an upload may have: one or more.</summary>
public sealed record UploadSize : IValueObject<long>
{
    private UploadSize(long value) => Value = value;

    public long Value { get; }

    public static UploadSize From(long value)
    {
        Ensure.That((decimal)value, nameof(value)).AtLeast(1m);
        return new UploadSize(value);
    }
}
