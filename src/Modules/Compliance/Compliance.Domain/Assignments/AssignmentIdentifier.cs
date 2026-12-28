namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>An assignment's identity, minted by Compliance as a Guid v7. An empty Guid is never one.</summary>
public sealed record AssignmentIdentifier : IValueObject<Guid>
{
    private AssignmentIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static AssignmentIdentifier New() => new(Guid.CreateVersion7());

    public static AssignmentIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new AssignmentIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
