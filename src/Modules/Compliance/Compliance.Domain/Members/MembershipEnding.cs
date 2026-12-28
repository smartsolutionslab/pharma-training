using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

/// <summary>
/// That Organisation ended a membership. Kept apart from the <see cref="Member"/>, so it is stored even when it arrives
/// before the membership started, and the member is never deleted.
/// </summary>
public sealed class MembershipEnding : Entity<MembershipIdentifier>
{
    private MembershipEnding(
        MembershipIdentifier id,
        PersonIdentifier person,
        PharmacyIdentifier pharmacy)
        : base(id)
    {
        Person = person;
        Pharmacy = pharmacy;
    }

    public PersonIdentifier Person { get; }

    public PharmacyIdentifier Pharmacy { get; }

    public static MembershipEnding Of(
        MembershipIdentifier id,
        PersonIdentifier person,
        PharmacyIdentifier pharmacy)
    {
        Ensure.That(id).IsNotNull();
        Ensure.That(person).IsNotNull();
        Ensure.That(pharmacy).IsNotNull();
        return new MembershipEnding(id, person, pharmacy);
    }
}
