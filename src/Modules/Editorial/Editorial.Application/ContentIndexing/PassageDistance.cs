namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;

/// <summary>
/// How far a found passage is from the question, as the index measures it (cosine distance): the nearer, the smaller.
/// It is the index's measure, taken as it comes.
/// </summary>
public sealed record PassageDistance : IValueObject<double>
{
    private PassageDistance(double value) => Value = value;

    public double Value { get; }

    public static PassageDistance From(double value) => new(value);
}
