namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>A chapter's identity within a course version, as Editorial published it. An empty Guid is never one.</summary>
public sealed record ChapterIdentifier : IValueObject<Guid>
{
    private ChapterIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static ChapterIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new ChapterIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
