using Certification = SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using Compliance = SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;
using Organisation = SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// Compliance and Certification copy Organisation's role table (#699, decided by the owner on 2026-12-09): every copy has
/// the same roles, and each role grants a capability that more than one module names the same way in each. The shared
/// names come from the modules' own enums, so a capability a second module starts to use is compared by itself.
/// </summary>
public class RoleCapabilityTablesAgreeTests
{
    private static readonly IReadOnlyList<RoleCapabilityTable> Tables =
    [
        RoleCapabilityTable.Of<Organisation.MembershipRole, Organisation.Capability>(
            "Organisation",
            (role, capability) => Organisation.RoleCapabilities.Grants(role, capability)),
        RoleCapabilityTable.Of<Compliance.MembershipRole, Compliance.Capability>(
            "Compliance",
            (role, capability) => Compliance.RoleCapabilities.Grants(role, capability)),
        RoleCapabilityTable.Of<Certification.MembershipRole, Certification.Capability>(
            "Certification",
            (role, capability) => Certification.RoleCapabilities.Grants(role, capability)),
    ];

    [Fact]
    public void The_modules_copies_of_the_role_table_agree() =>
        RoleCapabilityTables.Disagreements(Tables).ShouldBeEmpty();

    [Fact]
    public void Organisation_and_Compliance_share_AssignCourses_so_the_comparison_is_not_empty() =>
        Tables
            .SelectMany(table => table.Capabilities)
            .GroupBy(capability => capability)
            .Where(names => names.Count() > 1)
            .Select(names => names.Key)
            .ShouldContain("AssignCourses");
}
