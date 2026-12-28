namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A course version's identity. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record CourseVersionIdentifier : IValueObject<Guid>
{
    private CourseVersionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseVersionIdentifier New() => new(Guid.CreateVersion7());

    public static CourseVersionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseVersionIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
