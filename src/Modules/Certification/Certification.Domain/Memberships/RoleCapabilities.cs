namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;

/// <summary>Which capabilities each membership role grants, as Organisation grants them.</summary>
public static class RoleCapabilities
{
    extension(MembershipRole role)
    {
        /// <summary>MVP 1: the manager can do everything, an employee nothing administrative.</summary>
        public bool Grants(Capability capability) =>
            role == MembershipRole.Manager && Enum.IsDefined(capability);
    }
}
