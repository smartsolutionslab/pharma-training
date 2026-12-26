namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A course version's title as Editorial published it, guarded as Catalog's consumer guarded it: never null and never holding a NUL character, which PostgreSQL refuses. Otherwise kept as sent, untrimmed, an empty one included: nothing stricter, since a stored row is read back through it.
/// </summary>
public sealed record CourseTitle : IValueObject<string>
{
    private CourseTitle(string value) => Value = value;

    public string Value { get; }

    public static CourseTitle From(string value)
    {
        Ensure.That(value).IsNotNull().Satisfies(CatalogText.HoldsNoNul, CatalogText.NoNul);
        return new CourseTitle(value);
    }

    public override string ToString() => Value;
}
