using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// Who may do what in a pharmacy, decided by their own membership there, not by a realm role. Someone without an
/// active membership learns nothing about the pharmacy; a member whose role lacks the capability is told so.
/// Checked here, in the handler, because it is a capability of a membership in one pharmacy; a realm role is always a
/// module policy (docs/adr/0003-per-pharmacy-capabilities-are-checked-in-the-handler.md).
/// </summary>
public static class PharmacyAccess
{
    extension(Pharmacy pharmacy)
    {
        /// <summary>The caller's own active membership, when its role grants the capability.</summary>
        public Result<Membership> Require(
            PersonIdentifier person,
            Capability capability)
        {
            Ensure.That(pharmacy).IsNotNull();
            Ensure.That(person).IsNotNull();

            if (pharmacy.ActiveMembershipOf(person) is not { } membership)
            {
                return PharmacyFailures.NotFound(pharmacy.Id);
            }

            if (!membership.Role.Grants(capability)) return PharmacyFailures.CapabilityMissing();

            return membership;
        }
    }
}
