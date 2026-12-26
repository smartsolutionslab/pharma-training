namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// The blob reference of a PDF or video chapter as Editorial published it, kept and never answered; guarded as Catalog's consumer guarded it: never null and never holding a NUL character, which PostgreSQL refuses. Otherwise kept as sent: nothing stricter, since a stored row is read back through it.
/// </summary>
public sealed record ChapterFile : IValueObject<string>
{
    private ChapterFile(string value) => Value = value;

    public string Value { get; }

    public static ChapterFile From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(CatalogText.HoldsNoNul, CatalogText.NoNul);
        return new ChapterFile(value);
    }

    public override string ToString() => Value;
}
