namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>A published course version's identity, as Editorial published it. An empty Guid is never one.</summary>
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
