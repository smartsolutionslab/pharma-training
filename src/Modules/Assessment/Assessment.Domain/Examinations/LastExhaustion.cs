namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Whether an examination was ever exhausted: <see cref="NeverExhausted"/>, or <see cref="LastExhaustedAt"/> an instant.</summary>
public abstract record LastExhaustion
{
    public static implicit operator LastExhaustion(Timestamp instant) => new LastExhaustedAt(instant);
}
