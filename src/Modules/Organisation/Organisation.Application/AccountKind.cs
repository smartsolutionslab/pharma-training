namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>Whose a Keycloak account is, as far as an erasure may delete it: only a <see cref="Personal"/> one (docs/adr/0041).</summary>
public enum AccountKind
{
    /// <summary>A person's own account, which an erasure deletes.</summary>
    Personal,

    /// <summary>
    /// A staff account: it holds one of the <see cref="StaffRoles"/>, or any role of the <c>realm-management</c> client (a
    /// delegated realm administrator).
    /// </summary>
    Staff,

    /// <summary>A client's service account, whatever roles it holds.</summary>
    Service,
}
