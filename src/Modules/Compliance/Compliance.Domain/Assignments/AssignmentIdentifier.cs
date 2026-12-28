using System.Diagnostics.CodeAnalysis;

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

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out AssignmentIdentifier? id)
    {
        id = value == Guid.Empty ? null : new AssignmentIdentifier(value);
        return id is not null;
    }

    /// <summary>Binds a route or query value; the host answers 400 when it returns <see langword="false"/>.</summary>
    public static bool TryParse(
        string? value,
        IFormatProvider? provider,
        [NotNullWhen(true)] out AssignmentIdentifier? result) =>
        ValueParsing.TryParse<Guid, AssignmentIdentifier>(value, provider, TryFrom, out result);

    public override string ToString() => Value.ToString();
}
