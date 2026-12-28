namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>A course's identity, as Editorial minted it. An empty Guid is never one, as Catalog's consumers refused it; nothing stricter, since a stored row is read back through it.</summary>
public sealed record CourseIdentifier : IValueObject<Guid>
{
    private CourseIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
