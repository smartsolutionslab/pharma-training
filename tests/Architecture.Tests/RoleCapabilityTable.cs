namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>One module's copy of Organisation's role table (#699): its roles, its capabilities and what each role grants, by name.</summary>
public sealed record RoleCapabilityTable(
    string Module,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Capabilities,
    Func<string, string, bool> Grants)
{
    /// <summary>The table of a module's own <typeparamref name="TRole"/> and <typeparamref name="TCapability"/> enums.</summary>
    public static RoleCapabilityTable Of<TRole, TCapability>(
        string module,
        Func<TRole, TCapability, bool> grants)
        where TRole : struct, Enum
        where TCapability : struct, Enum =>
        new(
            module,
            Enum.GetNames<TRole>(),
            Enum.GetNames<TCapability>(),
            (role, capability) => grants(Enum.Parse<TRole>(role), Enum.Parse<TCapability>(capability)));
}
