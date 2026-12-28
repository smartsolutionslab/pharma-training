using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// A chapter's number among the chapters a model call sends, from one in the version's order: the number the model
/// answers with. It prints as the number, as a prompt shows it.
/// </summary>
public sealed record ChapterNumber : IValueObject<int>
{
    private ChapterNumber(int value) => Value = value;

    public int Value { get; }

    public static ChapterNumber From(int value)
    {
        Ensure.That(value).AtLeast(1);
        return new ChapterNumber(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
