namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>A course's identity, as Editorial published it. An empty Guid is never one.</summary>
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
