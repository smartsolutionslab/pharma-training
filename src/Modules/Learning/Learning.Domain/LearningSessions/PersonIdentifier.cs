namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

/// <summary>A person's identity: the Keycloak subject of the learner. An empty Guid is never one.</summary>
public sealed record PersonIdentifier : IValueObject<Guid>
{
    private PersonIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static PersonIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new PersonIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
