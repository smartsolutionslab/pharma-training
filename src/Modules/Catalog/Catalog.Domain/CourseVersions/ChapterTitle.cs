namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A chapter's title as Editorial published it, guarded as Catalog's consumer guarded it: never null and never holding a NUL character, which PostgreSQL refuses. Otherwise kept as sent, untrimmed, an empty one included: nothing stricter, since a stored row is read back through it.
/// </summary>
public sealed record ChapterTitle : IValueObject<string>
{
    private ChapterTitle(string value) => Value = value;

    public string Value { get; }

    public static ChapterTitle From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(CatalogText.HoldsNoNul, CatalogText.NoNul);
        return new ChapterTitle(value);
    }

    public override string ToString() => Value;
}
