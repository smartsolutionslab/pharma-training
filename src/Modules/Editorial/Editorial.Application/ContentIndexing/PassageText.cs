namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// The text of a passage of published course content, as it is indexed and as a search finds it: a header line with
/// the course and chapter title, a blank line and the piece (#616 D3). An author wrote it, so it is untrusted.
/// </summary>
public sealed record PassageText : IValueObject<string>
{
    private PassageText(string value) => Value = value;

    public string Value { get; }

    public static PassageText From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new PassageText(value);
    }
}
