namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// A passage's key in the index (#616 D3): <c>course/{course:N}/version/{version:N}/chapter/{chapter:N}/{number}</c>,
/// so a course's passages share the prefix <c>course/{course:N}/</c>.
/// </summary>
public sealed record PassageKey : IValueObject<string>
{
    private PassageKey(string value) => Value = value;

    public string Value { get; }

    public static PassageKey From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new PassageKey(value);
    }
}
