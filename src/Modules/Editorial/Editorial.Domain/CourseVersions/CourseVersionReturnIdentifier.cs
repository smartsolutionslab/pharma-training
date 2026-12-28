namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>The identity of one return of a course version. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record CourseVersionReturnIdentifier : IValueObject<Guid>
{
    private CourseVersionReturnIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static CourseVersionReturnIdentifier New() => new(Guid.CreateVersion7());

    public static CourseVersionReturnIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new CourseVersionReturnIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
