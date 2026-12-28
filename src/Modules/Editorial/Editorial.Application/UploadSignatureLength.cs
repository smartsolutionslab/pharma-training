namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>How many leading bytes of an upload tell whether it starts as its type does: one or more.</summary>
public sealed record UploadSignatureLength : IValueObject<int>
{
    private UploadSignatureLength(int value) => Value = value;

    public int Value { get; }

    public static UploadSignatureLength From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new UploadSignatureLength(value);
    }
}
