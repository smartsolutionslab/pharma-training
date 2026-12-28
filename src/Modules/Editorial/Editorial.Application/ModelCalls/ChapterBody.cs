namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// The text of a chapter as a model call sends it: a text chapter's Markdown, or a PDF's extracted text, possibly cut at
/// a limit. An author wrote it, so it reaches the model only as delimited data. It prints as the text.
/// </summary>
public sealed record ChapterBody : IValueObject<string>
{
    private ChapterBody(string value) => Value = value;

    public string Value { get; }

    public static ChapterBody From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new ChapterBody(value);
    }

    public override string ToString() => Value;
}
