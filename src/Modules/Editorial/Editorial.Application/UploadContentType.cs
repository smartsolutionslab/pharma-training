namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>The content type a browser uploads a file with, and the one an uploaded blob must declare (docs/adr/0002).</summary>
public sealed record UploadContentType : IValueObject<string>
{
    private UploadContentType(string value) => Value = value;

    public string Value { get; }

    public static UploadContentType From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new UploadContentType(value);
    }

    public override string ToString() => Value;
}
