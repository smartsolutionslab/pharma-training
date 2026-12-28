namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Exports;

/// <summary>The name of a file an export makes: the archive's own, or a PDF's within it.</summary>
public sealed record ExportFileName : IValueObject<string>
{
    private ExportFileName(string value) => Value = value;

    public string Value { get; }

    public static ExportFileName From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new ExportFileName(value);
    }
}
