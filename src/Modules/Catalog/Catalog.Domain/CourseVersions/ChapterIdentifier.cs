namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>A chapter's identity, as Editorial minted it. An empty Guid is never one, as Catalog's consumer refused it; nothing stricter, since a stored row is read back through it.</summary>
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
