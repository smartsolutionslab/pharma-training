namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>The name of a realm role, exactly as Keycloak has it: role names are case-sensitive.</summary>
public sealed record RealmRole : IValueObject<string>
{
    private RealmRole(string value) => Value = value;

    public string Value { get; }

    public static RealmRole From(string value)
    {
        Ensure.That(value).IsNotNull();
        return new RealmRole(value);
    }

    public override string ToString() => Value;
}
