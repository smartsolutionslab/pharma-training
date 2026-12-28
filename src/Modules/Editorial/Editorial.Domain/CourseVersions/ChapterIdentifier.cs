namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A chapter's identity within its course version. A new one is a time-ordered Guid v7; an empty Guid is never one.</summary>
public sealed record ChapterIdentifier : IValueObject<Guid>
{
    private ChapterIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static ChapterIdentifier New() => new(Guid.CreateVersion7());

    public static ChapterIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new ChapterIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
