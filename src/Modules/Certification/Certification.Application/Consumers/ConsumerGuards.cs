using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>The checks the consumers share on what another module sent.</summary>
internal static class ConsumerGuards
{
    /// <summary>Refuses a role Organisation does not define, by the field's name, so a poison message says which field.</summary>
    public static void IsKnown(MembershipRoleV1 role) =>
        Ensure.That((int)role, nameof(MembershipStartedV1.Role)).Satisfies(
            value => Enum.IsDefined((MembershipRoleV1)value),
            "is no role Certification knows.");

    extension(EnsuredString text)
    {
        /// <summary>PostgreSQL refuses a NUL character.</summary>
        public EnsuredString HasNoNulCharacter() =>
            text.Satisfies(
                value => !value.Contains('\0', StringComparison.Ordinal),
                "must not contain a NUL character.");
    }
}
