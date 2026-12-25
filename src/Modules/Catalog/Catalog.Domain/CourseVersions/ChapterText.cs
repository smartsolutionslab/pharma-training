namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// The Markdown of a text chapter as Editorial published it, guarded as Catalog's consumer guarded it: never null and never holding a NUL character, which PostgreSQL refuses. Otherwise kept as sent, untrimmed, an empty one included: nothing stricter, since a stored row is read back through it.
/// </summary>
public sealed record ChapterText : IValueObject<string>
{
    private ChapterText(string value) => Value = value;

    public string Value { get; }

    public static ChapterText From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(CatalogText.HoldsNoNul, CatalogText.NoNul);
        return new ChapterText(value);
    }

    public override string ToString() => Value;
}
