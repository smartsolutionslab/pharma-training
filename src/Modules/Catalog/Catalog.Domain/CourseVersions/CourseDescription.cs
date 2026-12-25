namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>
/// A course version's description as Editorial published it, guarded as Catalog's consumer guarded it: never blank,
/// never longer than Editorial allows, and never holding a NUL character, which PostgreSQL refuses. Otherwise kept as
/// sent, untrimmed: nothing stricter, since a stored row is read back through it.
/// </summary>
public sealed record CourseDescription : IValueObject<string>
{
    /// <summary>The longest description Editorial accepts, in UTF-16 code units (<c>string.Length</c>).</summary>
    public const int MaxLength = 500;

    private CourseDescription(string value) => Value = value;

    public string Value { get; }

    public static CourseDescription From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace().HasMaxLength(MaxLength).Satisfies(
            CatalogText.HoldsNoNul,
            CatalogText.NoNul);
        return new CourseDescription(value);
    }

    public override string ToString() => Value;
}
