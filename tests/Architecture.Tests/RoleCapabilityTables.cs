namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// Where the modules' copies of the role table disagree (#699): a role one copy lacks, or a role's grant of a capability
/// that more than one module's <c>Capability</c> enum names. A capability only one module names stays that module's own.
/// </summary>
public static class RoleCapabilityTables
{
    public static IReadOnlyList<string> Disagreements(IReadOnlyList<RoleCapabilityTable> tables)
    {
        List<string> disagreements = [];
        var roles = tables.SelectMany(table => table.Roles).Distinct(StringComparer.Ordinal).ToList();
        foreach (var role in roles)
        {
            var having = tables.Where(table => Names(table.Roles, role)).ToList();
            foreach (var lacking in tables.Except(having))
            {
                disagreements.Add($"{lacking.Module} has no role {role}, which {Modules(having)} {Verb(having, "has", "have")}.");
            }
        }

        var shared = tables
            .SelectMany(table => table.Capabilities)
            .GroupBy(capability => capability, StringComparer.Ordinal)
            .Where(names => names.Count() > 1)
            .Select(names => names.Key);
        foreach (var capability in shared)
        {
            var naming = tables.Where(table => Names(table.Capabilities, capability)).ToList();
            foreach (var role in roles.Where(role => naming.All(table => Names(table.Roles, role))))
            {
                var granting = naming.Where(table => table.Grants(role, capability)).ToList();
                if (granting.Count == 0 || granting.Count == naming.Count) continue;

                var refusing = naming.Except(granting).ToList();
                disagreements.Add(
                    $"{role}'s grant of {capability} differs: {Modules(granting)} {Verb(granting, "grants", "grant")} it; "
                    + $"{Modules(refusing)} {Verb(refusing, "does", "do")} not.");
            }
        }

        return disagreements;
    }

    private static bool Names(
        IReadOnlyList<string> names,
        string name) => names.Contains(name, StringComparer.Ordinal);

    private static string Modules(List<RoleCapabilityTable> tables) =>
        string.Join(" and ", tables.Select(table => table.Module));

    private static string Verb(
        List<RoleCapabilityTable> tables,
        string one,
        string several) => tables.Count == 1 ? one : several;
}
