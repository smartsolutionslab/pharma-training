namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.Memberships;

/// <summary>
/// A membership's identity, as Organisation minted it. An empty Guid is never one. Copied from Compliance's
/// <c>Compliance.Domain/Members/MembershipIdentifier.cs</c>.
/// </summary>
public sealed record MembershipIdentifier : IValueObject<Guid>
{
    private MembershipIdentifier(Guid value) => Value = value;

    public Guid Value { get; }

    public static MembershipIdentifier From(Guid value)
    {
        Ensure.That(value).IsNotEmpty();
        return new MembershipIdentifier(value);
    }

    public override string ToString() => Value.ToString();
}
