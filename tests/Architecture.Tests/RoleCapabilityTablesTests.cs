namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>The comparison itself (#699), on tables made up for it, so a disagreement is seen failing and named.</summary>
public class RoleCapabilityTablesTests
{
    [Fact]
    public void Tables_that_agree_have_no_disagreement() =>
        RoleCapabilityTables.Disagreements([
            Table("Organisation", ["Manager", "Employee"], ["ManageMembers", "AssignCourses"], ManagerOnly),
            Table("Compliance", ["Manager", "Employee"], ["AssignCourses", "ViewTeamCompliance"], ManagerOnly),
        ]).ShouldBeEmpty();

    [Fact]
    public void A_role_missing_in_a_copy_is_named_with_its_module()
    {
        var disagreements = RoleCapabilityTables.Disagreements([
            Table("Organisation", ["Manager", "Employee", "Trainee"], ["AssignCourses"], ManagerOnly),
            Table("Certification", ["Manager", "Employee"], ["ExportCertificates"], ManagerOnly),
        ]);

        disagreements.ShouldBe(["Certification has no role Trainee, which Organisation has."]);
    }

    [Fact]
    public void A_differing_grant_of_a_shared_capability_names_the_role_the_capability_and_the_modules()
    {
        var disagreements = RoleCapabilityTables.Disagreements([
            Table("Organisation", ["Manager", "Employee"], ["ManageMembers", "AssignCourses"], ManagerOnly),
            Table("Compliance", ["Manager", "Employee"], ["AssignCourses"], (_, _) => true),
        ]);

        disagreements.ShouldBe([
            "Employee's grant of AssignCourses differs: Compliance grants it; Organisation does not.",
        ]);
    }

    [Fact]
    public void A_capability_only_one_module_names_is_not_compared()
    {
        var disagreements = RoleCapabilityTables.Disagreements([
            Table("Organisation", ["Manager", "Employee"], ["ManageMembers"], ManagerOnly),
            Table("Compliance", ["Manager", "Employee"], ["ViewTeamCompliance"], (_, _) => true),
        ]);

        disagreements.ShouldBeEmpty();
    }

    [Fact]
    public void A_capability_a_second_module_starts_to_name_is_compared_without_listing_it()
    {
        var disagreements = RoleCapabilityTables.Disagreements([
            Table("Organisation", ["Manager", "Employee"], ["ManageMembers", "AssignCourses"], ManagerOnly),
            Table("Compliance", ["Manager", "Employee"], ["AssignCourses"], ManagerOnly),
            Table("Certification", ["Manager", "Employee"], ["ManageMembers"], (_, _) => false),
        ]);

        disagreements.ShouldBe([
            "Manager's grant of ManageMembers differs: Organisation grants it; Certification does not.",
        ]);
    }

    private static bool ManagerOnly(
        string role,
        string capability) => role == "Manager";

    private static RoleCapabilityTable Table(
        string module,
        IReadOnlyList<string> roles,
        IReadOnlyList<string> capabilities,
        Func<string, string, bool> grants) => new(module, roles, capabilities, grants);
}
