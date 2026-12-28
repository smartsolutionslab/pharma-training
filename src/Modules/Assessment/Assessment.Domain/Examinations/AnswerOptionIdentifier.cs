namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>An answer option of a published test question. An empty Guid is never one.</summary>
public sealed record AnswerOptionIdentifier : IValueObject<Guid>
{
    private AnswerOptionIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static AnswerOptionIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new AnswerOptionIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
