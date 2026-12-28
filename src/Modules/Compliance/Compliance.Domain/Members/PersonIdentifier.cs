using System.Diagnostics.CodeAnalysis;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

/// <summary>A person's identity, as Organisation minted it. An empty Guid is never one.</summary>
public sealed record PersonIdentifier : IValueObject<Guid>
{
    private PersonIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static PersonIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new PersonIdentifier(value);
    }

    public static bool TryFrom(
        Guid value,
        [NotNullWhen(true)] out PersonIdentifier? id)
    {
        id = value == Guid.Empty ? null : new PersonIdentifier(value);
        return id is not null;
    }

    public override string ToString() => Value.ToString();
}
