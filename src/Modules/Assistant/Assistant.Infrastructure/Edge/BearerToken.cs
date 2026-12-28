namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>The access token of the caller an agent runs for. It is a secret, so its text form never shows it.</summary>
internal sealed record BearerToken : IValueObject<string>
{
    private BearerToken(string value) => Value = value;

    public string Value { get; }

    public static BearerToken From(string value)
    {
        Ensure.That(value).IsNotNullOrWhiteSpace();
        return new BearerToken(value);
    }

    public override string ToString() => "(a bearer token)";
}
