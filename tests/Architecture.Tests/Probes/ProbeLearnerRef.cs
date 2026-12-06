namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A person's identity under a name that does not end in PersonId: a value object over a Guid all the same.</summary>
public sealed record ProbeLearnerRef : IValueObject<Guid>
{
    private ProbeLearnerRef(Guid value) => Value = value;

    public Guid Value { get; }

    public static ProbeLearnerRef From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();

        return new ProbeLearnerRef(value);
    }
}
