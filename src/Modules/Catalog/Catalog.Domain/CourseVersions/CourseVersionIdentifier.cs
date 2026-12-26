namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>A course version's identity, as Editorial minted it. An empty Guid is never one, as Catalog's consumers refused it; nothing stricter, since a stored row is read back through it.</summary>
public sealed record CourseVersionIdentifier : IValueObject<Guid>
{
    private CourseVersionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseVersionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseVersionIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
